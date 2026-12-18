// Nova.Library – Complete Library Management Service
// Blueprint: Section 13 – Local library, storage and database, T-15, T-16, T-52 to T-56

using System.Text.Json;
using Microsoft.Data.Sqlite;
using Nova.Core;
using Nova.Core.Models;
using Nova.Library.Database;
using Nova.Library.Models;

namespace Nova.Library.Services;

public sealed record WallpaperImportResult
{
    public required Wallpaper Wallpaper { get; init; }
    public bool IsDuplicate { get; init; }
    public string Sha256 { get; init; } = string.Empty;
}

public interface ILibraryService
{
    Task<Result<WallpaperImportResult>> ImportFileAsync(string sourceFilePath, string? creator = null, string? licence = null, CancellationToken ct = default);
    Task<IReadOnlyList<WallpaperImportResult>> BulkImportAsync(IEnumerable<string> filePaths, IProgress<(int Current, int Total, string CurrentFile)>? progress = null, CancellationToken ct = default);
    IReadOnlyList<Wallpaper> GetWallpapers(string? category = null, string? searchQuery = null, bool favoritesOnly = false, bool recentOnly = false);
    Task<int> CheckLibraryIntegrityAsync();
    Result RelocateMissingFile(int wallpaperId, string newPath);
    Result DeleteWallpaper(int wallpaperId, bool deleteFromDisk = false);
    Task<Result> ExportLibraryManifestAsync(string exportJsonPath);
}

public sealed class LibraryService : ILibraryService
{
    private readonly DatabaseManager _dbManager;
    private readonly WallpaperRepository _repository;
    private readonly string _libraryStorageDir;

    public LibraryService(DatabaseManager dbManager, WallpaperRepository repository, string? customStorageDir = null)
    {
        _dbManager = dbManager;
        _repository = repository;
        _libraryStorageDir = customStorageDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NOVA Live", "Library");
        Directory.CreateDirectory(_libraryStorageDir);
    }

    public async Task<Result<WallpaperImportResult>> ImportFileAsync(
        string sourceFilePath,
        string? creator = null,
        string? licence = null,
        CancellationToken ct = default)
    {
        return await Task.Run(() =>
        {
            // 1. Analyze and validate file signature, size and format
            var analysisResult = FileAnalyzer.Analyze(sourceFilePath);
            if (analysisResult.IsFailure)
            {
                return Result<WallpaperImportResult>.Fail(analysisResult.Error);
            }

            var analysis = analysisResult.Value;

            using var conn = _dbManager.CreateConnection();

            // 2. Hash-based duplicate detection (Blueprint T-15)
            using var dupCmd = conn.CreateCommand();
            dupCmd.CommandText = "SELECT wallpaper_id FROM wallpaper_files WHERE sha256 = @hash AND role = 'original' LIMIT 1;";
            dupCmd.Parameters.AddWithValue("@hash", analysis.Sha256);
            var existingWpId = dupCmd.ExecuteScalar();
            if (existingWpId is long l)
            {
                var existingWp = _repository.GetById((int)l);
                if (existingWp != null)
                {
                    return Result<WallpaperImportResult>.Ok(new WallpaperImportResult
                    {
                        Wallpaper = existingWp,
                        IsDuplicate = true,
                        Sha256 = analysis.Sha256
                    });
                }
            }

            // 3. Staging and persistent storage copy in <LocalApplicationData>/NOVA Live/Library/<uid>/
            var uid = Guid.NewGuid();
            var targetDir = Path.Combine(_libraryStorageDir, uid.ToString("N"));
            Directory.CreateDirectory(targetDir);
            var fileName = Path.GetFileName(sourceFilePath);
            var destinationPath = Path.Combine(targetDir, fileName);

            File.Copy(sourceFilePath, destinationPath, overwrite: true);

            // 4. Register in SQLite database
            using var tx = conn.BeginTransaction();
            try
            {
                var title = Path.GetFileNameWithoutExtension(sourceFilePath);
                var nowIso = DateTimeOffset.UtcNow.ToString("o");

                using var insertWp = conn.CreateCommand();
                insertWp.Transaction = tx;
                insertWp.CommandText = """
                    INSERT INTO wallpapers (uid, title, kind, engine_id, resource_class, resource_class_source, imported_at)
                    VALUES (@uid, @title, @kind, @engine_id, @resource_class, 'provisional', @imported_at);
                    SELECT last_insert_rowid();
                    """;
                insertWp.Parameters.AddWithValue("@uid", uid.ToString());
                insertWp.Parameters.AddWithValue("@title", title);
                insertWp.Parameters.AddWithValue("@kind", analysis.Kind.ToString().ToLowerInvariant());
                insertWp.Parameters.AddWithValue("@engine_id", analysis.EngineId);
                insertWp.Parameters.AddWithValue("@resource_class", analysis.ResourceClass.ToString().ToLowerInvariant());
                insertWp.Parameters.AddWithValue("@imported_at", nowIso);

                var newWpId = Convert.ToInt32(insertWp.ExecuteScalar());

                using var insertFile = conn.CreateCommand();
                insertFile.Transaction = tx;
                insertFile.CommandText = """
                    INSERT INTO wallpaper_files (wallpaper_id, role, rel_path, sha256, size_bytes, mime, width, height, fps_num, fps_den, duration_ms, codec, status)
                    VALUES (@wpId, 'original', @relPath, @hash, @size, @mime, @width, @height, @fpsNum, @fpsDen, @durationMs, @codec, 'present');
                    """;
                insertFile.Parameters.AddWithValue("@wpId", newWpId);
                insertFile.Parameters.AddWithValue("@relPath", destinationPath);
                insertFile.Parameters.AddWithValue("@hash", analysis.Sha256);
                insertFile.Parameters.AddWithValue("@size", analysis.SizeBytes);
                insertFile.Parameters.AddWithValue("@mime", analysis.Mime);
                insertFile.Parameters.AddWithValue("@width", (object?)analysis.Width ?? DBNull.Value);
                insertFile.Parameters.AddWithValue("@height", (object?)analysis.Height ?? DBNull.Value);
                insertFile.Parameters.AddWithValue("@fpsNum", (object?)analysis.FpsNum ?? DBNull.Value);
                insertFile.Parameters.AddWithValue("@fpsDen", (object?)analysis.FpsDen ?? DBNull.Value);
                insertFile.Parameters.AddWithValue("@durationMs", (object?)analysis.DurationMs ?? DBNull.Value);
                insertFile.Parameters.AddWithValue("@codec", (object?)analysis.Codec ?? DBNull.Value);
                insertFile.ExecuteNonQuery();

                using var insertSource = conn.CreateCommand();
                insertSource.Transaction = tx;
                insertSource.CommandText = """
                    INSERT INTO wallpaper_sources (wallpaper_id, acquired_via, creator, licence_name, licence_status)
                    VALUES (@wpId, 'manual_import', @creator, @licence, 'user_entered');
                    """;
                insertSource.Parameters.AddWithValue("@wpId", newWpId);
                insertSource.Parameters.AddWithValue("@creator", (object?)creator ?? "Local User");
                insertSource.Parameters.AddWithValue("@licence", (object?)licence ?? "Personal Use");
                insertSource.ExecuteNonQuery();

                tx.Commit();

                var createdWallpaper = _repository.GetById(newWpId);
                return Result<WallpaperImportResult>.Ok(new WallpaperImportResult
                {
                    Wallpaper = createdWallpaper!,
                    IsDuplicate = false,
                    Sha256 = analysis.Sha256
                });
            }
            catch (Exception ex)
            {
                tx.Rollback();
                return Result<WallpaperImportResult>.Fail(NovaErrorCode.DatabaseBusy, $"Database error during import: {ex.Message}");
            }
        }, ct);
    }

    public async Task<IReadOnlyList<WallpaperImportResult>> BulkImportAsync(
        IEnumerable<string> filePaths,
        IProgress<(int Current, int Total, string CurrentFile)>? progress = null,
        CancellationToken ct = default)
    {
        var list = filePaths.ToList();
        var results = new List<WallpaperImportResult>();

        for (int i = 0; i < list.Count; ++i)
        {
            ct.ThrowIfCancellationRequested();
            var path = list[i];
            progress?.Report((i + 1, list.Count, Path.GetFileName(path)));

            var res = await ImportFileAsync(path, ct: ct);
            if (res.IsSuccess)
            {
                results.Add(res.Value);
            }
        }

        return results;
    }

    public IReadOnlyList<Wallpaper> GetWallpapers(
        string? category = null,
        string? searchQuery = null,
        bool favoritesOnly = false,
        bool recentOnly = false)
    {
        using var conn = _dbManager.CreateConnection();
        using var cmd = conn.CreateCommand();

        var sql = """
            SELECT w.id, w.uid, w.title, w.kind, w.engine_id, w.resource_class, w.resource_class_source,
                   w.imported_at, w.last_applied_at,
                   f.id as file_id, f.role, f.rel_path, f.sha256, f.size_bytes, f.mime, f.width, f.height,
                   f.fps_num, f.fps_den, f.duration_ms, f.codec, f.bitrate, f.has_audio, f.status,
                   s.acquired_via, s.creator, s.licence_name, s.attribution_text, s.licence_status,
                   CASE WHEN fav.wallpaper_id IS NOT NULL THEN 1 ELSE 0 END AS is_favorite
            FROM wallpapers w
            LEFT JOIN wallpaper_files f ON f.wallpaper_id = w.id AND f.role = 'original'
            LEFT JOIN wallpaper_sources s ON s.wallpaper_id = w.id
            LEFT JOIN favorites fav ON fav.wallpaper_id = w.id
            WHERE w.removed_at IS NULL
            """;

        if (favoritesOnly)
        {
            sql += " AND fav.wallpaper_id IS NOT NULL";
        }

        if (recentOnly)
        {
            sql += " AND w.last_applied_at IS NOT NULL";
        }

        if (!string.IsNullOrWhiteSpace(category) && !category.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            sql += " AND LOWER(w.kind) = @category";
            cmd.Parameters.AddWithValue("@category", category.ToLowerInvariant());
        }

        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            sql += " AND (w.title LIKE @query OR s.creator LIKE @query)";
            cmd.Parameters.AddWithValue("@query", $"%{searchQuery.Trim()}%");
        }

        if (recentOnly)
        {
            sql += " ORDER BY w.last_applied_at DESC";
        }
        else
        {
            sql += " ORDER BY w.id DESC";
        }

        cmd.CommandText = sql;

        var list = new List<Wallpaper>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var wp = WallpaperRepository.ReadWallpaperRow(reader);
            list.Add(wp);
        }

        return list;
    }

    public async Task<int> CheckLibraryIntegrityAsync()
    {
        return await Task.Run(() =>
        {
            using var conn = _dbManager.CreateConnection();
            using var selectCmd = conn.CreateCommand();
            selectCmd.CommandText = "SELECT id, rel_path, status FROM wallpaper_files WHERE role = 'original';";

            var files = new List<(int Id, string Path, string CurrentStatus)>();
            using (var reader = selectCmd.ExecuteReader())
            {
                while (reader.Read())
                {
                    files.Add((reader.GetInt32(0), reader.GetString(1), reader.GetString(2)));
                }
            }

            int missingCount = 0;
            using var tx = conn.BeginTransaction();

            foreach (var (fileId, path, currentStatus) in files)
            {
                bool exists = File.Exists(path);
                string newStatus = exists ? "present" : "missing";

                if (!exists) missingCount++;

                if (newStatus != currentStatus)
                {
                    using var updateCmd = conn.CreateCommand();
                    updateCmd.Transaction = tx;
                    updateCmd.CommandText = "UPDATE wallpaper_files SET status = @status WHERE id = @id;";
                    updateCmd.Parameters.AddWithValue("@status", newStatus);
                    updateCmd.Parameters.AddWithValue("@id", fileId);
                    updateCmd.ExecuteNonQuery();
                }
            }

            tx.Commit();
            return missingCount;
        });
    }

    public Result RelocateMissingFile(int wallpaperId, string newPath)
    {
        if (!File.Exists(newPath))
            return Result.Fail(NovaErrorCode.FileNotFound, $"File not found: {newPath}");

        using var conn = _dbManager.CreateConnection();
        using var queryCmd = conn.CreateCommand();
        queryCmd.CommandText = "SELECT id, sha256 FROM wallpaper_files WHERE wallpaper_id = @wpId AND role = 'original' LIMIT 1;";
        queryCmd.Parameters.AddWithValue("@wpId", wallpaperId);

        int fileId = 0;
        string? expectedHash = null;
        using (var reader = queryCmd.ExecuteReader())
        {
            if (reader.Read())
            {
                fileId = reader.GetInt32(0);
                expectedHash = reader.GetString(1);
            }
        }

        if (fileId == 0)
            return Result.Fail(NovaErrorCode.FileNotFound, "Wallpaper file record not found.");

        var newHash = FileAnalyzer.ComputeSha256(newPath);
        if (!string.Equals(expectedHash, newHash, StringComparison.OrdinalIgnoreCase))
        {
            return Result.Fail(NovaErrorCode.PackageHashMismatch, "The selected file content does not match the original file hash.");
        }

        using var updateCmd = conn.CreateCommand();
        updateCmd.CommandText = "UPDATE wallpaper_files SET rel_path = @path, status = 'present' WHERE id = @id;";
        updateCmd.Parameters.AddWithValue("@path", Path.GetFullPath(newPath));
        updateCmd.Parameters.AddWithValue("@id", fileId);
        updateCmd.ExecuteNonQuery();

        return Result.Ok();
    }

    public Result DeleteWallpaper(int wallpaperId, bool deleteFromDisk = false)
    {
        using var conn = _dbManager.CreateConnection();
        if (deleteFromDisk)
        {
            using var fileCmd = conn.CreateCommand();
            fileCmd.CommandText = "SELECT rel_path FROM wallpaper_files WHERE wallpaper_id = @id;";
            fileCmd.Parameters.AddWithValue("@id", wallpaperId);
            using (var reader = fileCmd.ExecuteReader())
            {
                while (reader.Read())
                {
                    var path = reader.GetString(0);
                    try { if (File.Exists(path)) File.Delete(path); } catch { }
                }
            }

            using var delCmd = conn.CreateCommand();
            delCmd.CommandText = "DELETE FROM wallpapers WHERE id = @id;";
            delCmd.Parameters.AddWithValue("@id", wallpaperId);
            delCmd.ExecuteNonQuery();
        }
        else
        {
            using var updateCmd = conn.CreateCommand();
            updateCmd.CommandText = "UPDATE wallpapers SET removed_at = datetime('now') WHERE id = @id;";
            updateCmd.Parameters.AddWithValue("@id", wallpaperId);
            updateCmd.ExecuteNonQuery();
        }

        return Result.Ok();
    }

    public async Task<Result> ExportLibraryManifestAsync(string exportJsonPath)
    {
        return await Task.Run(() =>
        {
            try
            {
                var all = GetWallpapers();
                var items = all.Select(w => new
                {
                    w.Uid,
                    w.Title,
                    Kind = w.Kind.ToString(),
                    w.EngineId,
                    ResourceClass = w.ResourceClass.ToString(),
                    w.ImportedAt,
                    OriginalFile = w.PrimaryFile != null ? new
                    {
                        w.PrimaryFile.Sha256,
                        w.PrimaryFile.SizeBytes,
                        w.PrimaryFile.Mime,
                        w.PrimaryFile.Width,
                        w.PrimaryFile.Height
                    } : null
                });

                var json = JsonSerializer.Serialize(items, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(exportJsonPath, json);
                return Result.Ok();
            }
            catch (Exception ex)
            {
                return Result.Fail(NovaErrorCode.InternalError, $"Failed to export manifest: {ex.Message}");
            }
        });
    }
}
