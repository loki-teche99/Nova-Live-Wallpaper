// Nova.Library – Download Manager Service
// Blueprint: Section 12 – Embedded browser and download manager, T-11 to T-14

using System.Collections.ObjectModel;
using Nova.Core;
using Nova.Library.Database;
using Nova.Library.Models;

namespace Nova.Library.Services;

public sealed record DownloadItem
{
    public int Id { get; init; }
    public Guid Uid { get; init; } = Guid.NewGuid();
    public string Url { get; init; } = string.Empty;
    public string? PageUrl { get; init; }
    public string FileName { get; init; } = string.Empty;
    public string StagingPath { get; init; } = string.Empty;
    public string State { get; set; } = "downloading"; // "downloading"|"completed"|"failed"|"cancelled"
    public long BytesReceived { get; set; }
    public long? TotalBytes { get; set; }
    public string? Mime { get; set; }
    public string? Sha256 { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTimeOffset StartedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAt { get; set; }

    public double ProgressPercentage => TotalBytes.HasValue && TotalBytes.Value > 0
        ? Math.Min(100.0, Math.Round((double)BytesReceived / TotalBytes.Value * 100.0, 1))
        : 0.0;

    public string ProgressDisplay => TotalBytes.HasValue && TotalBytes.Value > 0
        ? $"{BytesReceived / (1024 * 1024):F1} MB / {TotalBytes.Value / (1024 * 1024):F1} MB ({ProgressPercentage}%)"
        : $"{BytesReceived / (1024 * 1024):F1} MB";

    public bool CanImport => string.Equals(State, "completed", StringComparison.OrdinalIgnoreCase);
}

public interface IDownloadManager
{
    IReadOnlyList<DownloadItem> GetAllDownloads(string? stateFilter = null);
    DownloadItem RegisterDownload(string url, string? pageUrl, string fileName, string stagingPath, long? totalBytes);
    void UpdateProgress(Guid uid, long bytesReceived, long? totalBytes);
    Task<Result<WallpaperImportResult?>> CompleteDownloadAsync(Guid uid, string? sha256 = null, bool autoImport = true);
    void FailDownload(Guid uid, string reason);
    void CancelDownload(Guid uid);
    void DeleteDownload(Guid uid, bool deleteFile = true);
}

public sealed class DownloadManager : IDownloadManager
{
    private readonly DatabaseManager _dbManager;
    private readonly ILibraryService? _libraryService;
    private readonly string _downloadsDir;
    private readonly Lock _lock = new();

    public DownloadManager(DatabaseManager dbManager, ILibraryService? libraryService = null, string? customDownloadsDir = null)
    {
        _dbManager = dbManager;
        _libraryService = libraryService;
        _downloadsDir = customDownloadsDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NOVA Live", "Downloads");
        Directory.CreateDirectory(_downloadsDir);
        Directory.CreateDirectory(Path.Combine(_downloadsDir, "staging"));
    }

    public string GetStagingDirectory() => Path.Combine(_downloadsDir, "staging");

    public IReadOnlyList<DownloadItem> GetAllDownloads(string? stateFilter = null)
    {
        using var conn = _dbManager.CreateConnection();
        using var cmd = conn.CreateCommand();

        var sql = "SELECT id, uid, url, page_url, file_name, staging_path, state, bytes_received, total_bytes, mime, sha256, interrupt_reason, started_at, completed_at FROM downloads";
        if (!string.IsNullOrWhiteSpace(stateFilter) && !stateFilter.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            sql += " WHERE LOWER(state) = @state";
            cmd.Parameters.AddWithValue("@state", stateFilter.ToLowerInvariant());
        }
        sql += " ORDER BY id DESC;";
        cmd.CommandText = sql;

        var list = new List<DownloadItem>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new DownloadItem
            {
                Id = reader.GetInt32(0),
                Uid = Guid.Parse(reader.GetString(1)),
                Url = reader.GetString(2),
                PageUrl = reader.IsDBNull(3) ? null : reader.GetString(3),
                FileName = reader.GetString(4),
                StagingPath = reader.IsDBNull(5) ? "" : reader.GetString(5),
                State = reader.GetString(6),
                BytesReceived = reader.GetInt64(7),
                TotalBytes = reader.IsDBNull(8) ? null : reader.GetInt64(8),
                Mime = reader.IsDBNull(9) ? null : reader.GetString(9),
                Sha256 = reader.IsDBNull(10) ? null : reader.GetString(10),
                ErrorMessage = reader.IsDBNull(11) ? null : reader.GetString(11),
                StartedAt = DateTimeOffset.Parse(reader.GetString(12)),
                CompletedAt = reader.IsDBNull(13) ? null : DateTimeOffset.Parse(reader.GetString(13))
            });
        }

        return list;
    }

    public DownloadItem RegisterDownload(string url, string? pageUrl, string fileName, string stagingPath, long? totalBytes)
    {
        var uid = Guid.NewGuid();
        var item = new DownloadItem
        {
            Uid = uid,
            Url = url,
            PageUrl = pageUrl,
            FileName = fileName,
            StagingPath = stagingPath,
            State = "downloading",
            BytesReceived = 0,
            TotalBytes = totalBytes,
            StartedAt = DateTimeOffset.UtcNow
        };

        using var conn = _dbManager.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO downloads (uid, url, page_url, file_name, staging_path, state, bytes_received, total_bytes, started_at)
            VALUES (@uid, @url, @pageUrl, @fileName, @stagingPath, 'downloading', 0, @totalBytes, @startedAt);
            SELECT last_insert_rowid();
            """;
        cmd.Parameters.AddWithValue("@uid", uid.ToString());
        cmd.Parameters.AddWithValue("@url", url);
        cmd.Parameters.AddWithValue("@pageUrl", (object?)pageUrl ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@fileName", fileName);
        cmd.Parameters.AddWithValue("@stagingPath", stagingPath);
        cmd.Parameters.AddWithValue("@totalBytes", (object?)totalBytes ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@startedAt", item.StartedAt.ToString("o"));

        var id = Convert.ToInt32(cmd.ExecuteScalar());
        return item with { Id = id };
    }

    public void UpdateProgress(Guid uid, long bytesReceived, long? totalBytes)
    {
        lock (_lock)
        {
            using var conn = _dbManager.CreateConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                UPDATE downloads
                SET bytes_received = @received, total_bytes = coalesce(@total, total_bytes)
                WHERE uid = @uid AND state = 'downloading';
                """;
            cmd.Parameters.AddWithValue("@received", bytesReceived);
            cmd.Parameters.AddWithValue("@total", (object?)totalBytes ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@uid", uid.ToString());
            cmd.ExecuteNonQuery();
        }
    }

    public async Task<Result<WallpaperImportResult?>> CompleteDownloadAsync(Guid uid, string? sha256 = null, bool autoImport = true)
    {
        string? stagingPath = null;
        using (var conn = _dbManager.CreateConnection())
        {
            using var selectCmd = conn.CreateCommand();
            selectCmd.CommandText = "SELECT staging_path, file_name FROM downloads WHERE uid = @uid LIMIT 1;";
            selectCmd.Parameters.AddWithValue("@uid", uid.ToString());
            using var reader = selectCmd.ExecuteReader();
            if (reader.Read())
            {
                stagingPath = reader.GetString(0);
            }
        }

        if (string.IsNullOrEmpty(stagingPath) || !File.Exists(stagingPath))
        {
            FailDownload(uid, "Downloaded file not found on disk.");
            return Result<WallpaperImportResult?>.Fail(NovaErrorCode.FileNotFound, "Staged download file not found.");
        }

        var hash = sha256 ?? FileAnalyzer.ComputeSha256(stagingPath);

        using (var conn = _dbManager.CreateConnection())
        {
            using var updateCmd = conn.CreateCommand();
            updateCmd.CommandText = """
                UPDATE downloads
                SET state = 'completed', sha256 = @hash, completed_at = @now
                WHERE uid = @uid;
                """;
            updateCmd.Parameters.AddWithValue("@hash", hash);
            updateCmd.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToString("o"));
            updateCmd.Parameters.AddWithValue("@uid", uid.ToString());
            updateCmd.ExecuteNonQuery();
        }

        if (autoImport && _libraryService != null)
        {
            var importRes = await _libraryService.ImportFileAsync(stagingPath);
            if (importRes.IsSuccess)
            {
                // Update download row with wallpaper_id
                using var conn = _dbManager.CreateConnection();
                using var linkCmd = conn.CreateCommand();
                linkCmd.CommandText = "UPDATE downloads SET wallpaper_id = @wpId WHERE uid = @uid;";
                linkCmd.Parameters.AddWithValue("@wpId", importRes.Value.Wallpaper.Id);
                linkCmd.Parameters.AddWithValue("@uid", uid.ToString());
                linkCmd.ExecuteNonQuery();

                return Result<WallpaperImportResult?>.Ok(importRes.Value);
            }
        }

        return Result<WallpaperImportResult?>.Ok(null);
    }

    public void FailDownload(Guid uid, string reason)
    {
        using var conn = _dbManager.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE downloads
            SET state = 'failed', interrupt_reason = @reason, completed_at = @now
            WHERE uid = @uid;
            """;
        cmd.Parameters.AddWithValue("@reason", reason);
        cmd.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToString("o"));
        cmd.Parameters.AddWithValue("@uid", uid.ToString());
        cmd.ExecuteNonQuery();
    }

    public void CancelDownload(Guid uid)
    {
        using var conn = _dbManager.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE downloads
            SET state = 'cancelled', completed_at = @now
            WHERE uid = @uid;
            """;
        cmd.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToString("o"));
        cmd.Parameters.AddWithValue("@uid", uid.ToString());
        cmd.ExecuteNonQuery();
    }

    public void DeleteDownload(Guid uid, bool deleteFile = true)
    {
        string? path = null;
        using (var conn = _dbManager.CreateConnection())
        {
            using var queryCmd = conn.CreateCommand();
            queryCmd.CommandText = "SELECT staging_path FROM downloads WHERE uid = @uid;";
            queryCmd.Parameters.AddWithValue("@uid", uid.ToString());
            path = queryCmd.ExecuteScalar() as string;

            using var delCmd = conn.CreateCommand();
            delCmd.CommandText = "DELETE FROM downloads WHERE uid = @uid;";
            delCmd.Parameters.AddWithValue("@uid", uid.ToString());
            delCmd.ExecuteNonQuery();
        }

        if (deleteFile && !string.IsNullOrEmpty(path) && File.Exists(path))
        {
            try { File.Delete(path); } catch { }
        }
    }
}
