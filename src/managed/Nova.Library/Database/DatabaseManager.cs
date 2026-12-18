// Nova.Library – SQLite Database Manager
// Blueprint: Section 13 – Local library, storage and database
// Blueprint: ADR-7 – SQLite in WAL mode through Microsoft.Data.Sqlite, hand-written SQL, forward-only migrations

using Microsoft.Data.Sqlite;
using Nova.Core;
using Nova.Core.Settings;
using System.Text.Json;

namespace Nova.Library.Database;

public sealed class DatabaseManager : IDisposable
{
    private readonly string _connectionString;
    private readonly string _dbPath;

    public DatabaseManager(string dbPath)
    {
        _dbPath = dbPath;
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            DefaultTimeout = 5000,
            ForeignKeys = true,
        };
        _connectionString = builder.ToString();
    }

    public static string GetDefaultDatabasePath()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var dir = Path.Combine(localAppData, "NOVA Live");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, "nova.db");
    }

    public SqliteConnection CreateConnection()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode = WAL; PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 5000;";
        cmd.ExecuteNonQuery();

        return conn;
    }

    public Result Initialize()
    {
        try
        {
            var dir = Path.GetDirectoryName(_dbPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            using var conn = CreateConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA user_version;";
            var versionObj = cmd.ExecuteScalar();
            var currentVer = versionObj is long l ? (int)l : 0;

            if (currentVer < 1)
            {
                using var tx = conn.BeginTransaction();
                using var migrateCmd = conn.CreateCommand();
                migrateCmd.Transaction = tx;
                migrateCmd.CommandText = SchemaMigrations.InitialSchema_V1;
                migrateCmd.ExecuteNonQuery();

                using var setVerCmd = conn.CreateCommand();
                setVerCmd.Transaction = tx;
                setVerCmd.CommandText = $"PRAGMA user_version = {SchemaMigrations.CurrentVersion};";
                setVerCmd.ExecuteNonQuery();

                tx.Commit();
            }

            // Ensure catalog is seeded
            var repo = new WallpaperRepository(this);
            repo.EnsureSeeded();

            return Result.Ok();
        }
        catch (Exception ex)
        {
            return Result.Fail(NovaErrorCode.MigrationFailed, $"Failed to initialize database: {ex.Message}");
        }
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
    }
}
