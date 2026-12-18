// Nova.Tests – Exhaustive Connection-Level SQLite Integrity & Foreign Key Tests
using Microsoft.Data.Sqlite;
using Nova.Core;
using Nova.Core.Models;
using Nova.Library.Database;
using Nova.Library.Services;
using Xunit;

namespace Nova.Tests;

public sealed class DatabaseIntegrityConnectionTests : IDisposable
{
    private readonly string _tempDbPath;
    private readonly DatabaseManager _dbManager;

    public DatabaseIntegrityConnectionTests()
    {
        _tempDbPath = Path.Combine(Path.GetTempPath(), $"nova_db_integrity_{Guid.NewGuid():N}.db");
        _dbManager = new DatabaseManager(_tempDbPath);
        var initResult = _dbManager.Initialize();
        Assert.True(initResult.IsSuccess);
    }

    public void Dispose()
    {
        _dbManager.Dispose();
        try
        {
            if (File.Exists(_tempDbPath)) File.Delete(_tempDbPath);
            var wal = _tempDbPath + "-wal";
            if (File.Exists(wal)) File.Delete(wal);
            var shm = _tempDbPath + "-shm";
            if (File.Exists(shm)) File.Delete(shm);
        }
        catch { }
    }

    [Fact]
    public void EveryConnection_HasForeignKeysEnabledByDefault()
    {
        // Test 5 separate independent connections to ensure PRAGMA foreign_keys=ON is active on every connection
        for (int i = 0; i < 5; i++)
        {
            using var conn = _dbManager.CreateConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA foreign_keys;";
            var fkStatus = Convert.ToInt32(cmd.ExecuteScalar());
            Assert.Equal(1, fkStatus); // 1 = ON
        }
    }

    [Fact]
    public void ForeignKeyConstraint_RejectsOrphanChildInsert()
    {
        using var conn = _dbManager.CreateConnection();
        using var cmd = conn.CreateCommand();

        // Attempt to insert a wallpaper_files row referencing a non-existent wallpaper_id (999999)
        cmd.CommandText = @"
            INSERT INTO wallpaper_files (wallpaper_id, role, rel_path, sha256, size_bytes, status)
            VALUES (999999, 'original', 'fake.mp4', 'abc123hash', 1024, 'present');
        ";

        var ex = Assert.Throws<SqliteException>(() => cmd.ExecuteNonQuery());
        Assert.Equal(19, ex.SqliteErrorCode); // SQLITE_CONSTRAINT
        Assert.Contains("FOREIGN KEY constraint failed", ex.Message);
    }

    [Fact]
    public void CascadeDelete_RemovesChildRecordsWhenParentIsDeleted()
    {
        long newId;
        using (var conn = _dbManager.CreateConnection())
        {
            using var insertParentCmd = conn.CreateCommand();
            insertParentCmd.CommandText = @"
                INSERT INTO wallpapers (uid, title, kind, engine_id, resource_class, imported_at)
                VALUES (@uid, 'Cascade Test Wallpaper', 'video', 'video', 'low', datetime('now'));
                SELECT last_insert_rowid();
            ";
            insertParentCmd.Parameters.AddWithValue("@uid", Guid.NewGuid().ToString("D"));
            newId = Convert.ToInt64(insertParentCmd.ExecuteScalar());

            using var insertChildCmd = conn.CreateCommand();
            insertChildCmd.CommandText = @"
                INSERT INTO wallpaper_files (wallpaper_id, role, rel_path, sha256, size_bytes, status)
                VALUES (@id, 'original', 'cascade.mp4', 'cascadehash789', 4096, 'present');
            ";
            insertChildCmd.Parameters.AddWithValue("@id", newId);
            insertChildCmd.ExecuteNonQuery();

            // Verify child exists
            using var verifyChildCmd = conn.CreateCommand();
            verifyChildCmd.CommandText = "SELECT COUNT(*) FROM wallpaper_files WHERE wallpaper_id = @id;";
            verifyChildCmd.Parameters.AddWithValue("@id", newId);
            Assert.Equal(1, Convert.ToInt32(verifyChildCmd.ExecuteScalar()));

            // Delete parent
            using var deleteParentCmd = conn.CreateCommand();
            deleteParentCmd.CommandText = "DELETE FROM wallpapers WHERE id = @id;";
            deleteParentCmd.Parameters.AddWithValue("@id", newId);
            deleteParentCmd.ExecuteNonQuery();

            // Verify child row was cascaded and removed
            using var verifyGoneCmd = conn.CreateCommand();
            verifyGoneCmd.CommandText = "SELECT COUNT(*) FROM wallpaper_files WHERE wallpaper_id = @id;";
            verifyGoneCmd.Parameters.AddWithValue("@id", newId);
            Assert.Equal(0, Convert.ToInt32(verifyGoneCmd.ExecuteScalar()));
        }
    }

    [Fact]
    public void Transaction_Rollback_PreservesStateAtomically()
    {
        using var conn = _dbManager.CreateConnection();

        long countBefore;
        using (var countCmd = conn.CreateCommand())
        {
            countCmd.CommandText = "SELECT COUNT(*) FROM wallpapers;";
            countBefore = Convert.ToInt64(countCmd.ExecuteScalar());
        }

        using (var tx = conn.BeginTransaction())
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = @"
                INSERT INTO wallpapers (uid, title, kind, engine_id, resource_class, imported_at)
                VALUES (@uid, 'Aborted Wallpaper', 'video', 'video', 'low', datetime('now'));
            ";
            cmd.Parameters.AddWithValue("@uid", Guid.NewGuid().ToString("D"));
            cmd.ExecuteNonQuery();

            // Explicit rollback
            tx.Rollback();
        }

        using (var verifyCmd = conn.CreateCommand())
        {
            verifyCmd.CommandText = "SELECT COUNT(*) FROM wallpapers;";
            var countAfter = Convert.ToInt64(verifyCmd.ExecuteScalar());
            Assert.Equal(countBefore, countAfter);
        }
    }

    [Fact]
    public void WalMode_IsActiveOnAllConnections()
    {
        using var conn = _dbManager.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode;";
        var journalMode = cmd.ExecuteScalar()?.ToString()?.ToLowerInvariant();
        Assert.Equal("wal", journalMode);
    }

    [Fact]
    public void DownloadManager_Connection_ForeignKeys_And_Persistence()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "nova_dl_mgr_int_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var repo = new WallpaperRepository(_dbManager);
            var libService = new LibraryService(_dbManager, repo, Path.Combine(tempDir, "Library"));
            var dlMgr = new DownloadManager(_dbManager, libService, Path.Combine(tempDir, "Downloads"));

            var item = dlMgr.RegisterDownload(
                url: "https://example.com/test_video.mp4",
                pageUrl: "https://example.com/browse",
                fileName: "test_video.mp4",
                stagingPath: Path.Combine(tempDir, "test_video.mp4"),
                totalBytes: 5_000_000
            );

            Assert.True(item.Id > 0);
            Assert.Equal("downloading", item.State);

            dlMgr.UpdateProgress(item.Uid, 2_500_000, 5_000_000);
            var all = dlMgr.GetAllDownloads();
            var updated = all.First(d => d.Uid == item.Uid);
            Assert.Equal(2_500_000, updated.BytesReceived);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }
}
