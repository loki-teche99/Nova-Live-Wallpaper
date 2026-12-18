// Nova.Library – Static Wallpaper Import & End-to-End Workflow Service
// Blueprint: Section 6.1 – Static wallpapers, Section 13 – Local library, T-01 to T-04, T-15, T-16

using System.Security.Cryptography;
using Nova.Core;
using Nova.Core.Desktop;
using Nova.Core.Models;
using Nova.Library.Database;

namespace Nova.Library.Services;

public sealed record ImageImportResult
{
    public Wallpaper Wallpaper { get; init; } = null!;
    public bool IsDuplicate { get; init; }
    public string Sha256 { get; init; } = string.Empty;
}

public interface IStaticWallpaperWorkflowService
{
    Result<ImageImportResult> ImportImage(string sourceFilePath, string? creator = null, string? licence = null);
    Result ApplyWallpaper(int wallpaperId, string monitorKey, bool applyToShell = true, DesktopWallpaperPosition position = DesktopWallpaperPosition.Fill);
    Result RestorePreviousWallpaper(string monitorKey, bool applyToShell = true);
    IReadOnlyList<DesktopMonitorInfo> GetAvailableMonitors();
}

public sealed class StaticWallpaperWorkflowService : IStaticWallpaperWorkflowService
{
    private readonly DatabaseManager _dbManager;
    private readonly WallpaperRepository _repository;
    private readonly IDesktopWallpaperService _desktopWallpaperService;

    // Magic byte signatures for supported image formats
    private static readonly byte[] PngMagic = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] JpegMagic = [0xFF, 0xD8, 0xFF];
    private static readonly byte[] BmpMagic = [0x42, 0x4D];
    private static readonly byte[] RiffMagic = [0x52, 0x49, 0x46, 0x46]; // WEBP RIFF header

    public StaticWallpaperWorkflowService(
        DatabaseManager dbManager,
        WallpaperRepository repository,
        IDesktopWallpaperService desktopWallpaperService)
    {
        _dbManager = dbManager;
        _repository = repository;
        _desktopWallpaperService = desktopWallpaperService;
    }

    /// <summary>
    /// Validates the file signature (magic bytes) to prevent disguised executables (T-16).
    /// </summary>
    public static Result<string> ValidateImageSignature(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return Result<string>.Fail(NovaErrorCode.FileNotFound, $"File not found: {filePath}");
        }

        Span<byte> header = stackalloc byte[16];
        using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var bytesRead = fs.Read(header);
            if (bytesRead < 4)
            {
                return Result<string>.Fail(NovaErrorCode.FileCorrupted, "File header is too short.");
            }
        }

        // Check PNG
        if (header.Length >= 8 && header[..8].SequenceEqual(PngMagic))
            return Result<string>.Ok("image/png");

        // Check JPEG
        if (header[..3].SequenceEqual(JpegMagic))
            return Result<string>.Ok("image/jpeg");

        // Check BMP
        if (header[..2].SequenceEqual(BmpMagic))
            return Result<string>.Ok("image/bmp");

        // Check WEBP (RIFF .... WEBP)
        if (header[..4].SequenceEqual(RiffMagic))
            return Result<string>.Ok("image/webp");

        return Result<string>.Fail(NovaErrorCode.FileTypeRejected, "File signature does not match any supported image format (PNG, JPEG, BMP, WEBP).");
    }

    /// <summary>
    /// Computes the SHA-256 hash of a file for duplicate detection.
    /// </summary>
    public static string ComputeSha256(string filePath)
    {
        using var sha = SHA256.Create();
        using var fs = File.OpenRead(filePath);
        var hashBytes = sha.ComputeHash(fs);
        return Convert.ToHexStringLower(hashBytes);
    }

    /// <summary>
    /// Step 1–5: Imports, validates signature, hashes, checks duplicates, and registers image in SQLite.
    /// </summary>
    public Result<ImageImportResult> ImportImage(string sourceFilePath, string? creator = null, string? licence = null)
    {
        if (string.IsNullOrWhiteSpace(sourceFilePath) || !File.Exists(sourceFilePath))
        {
            return Result<ImageImportResult>.Fail(NovaErrorCode.FileNotFound, $"Source file not found: {sourceFilePath}");
        }

        // 1. Validate signature & format
        var sigResult = ValidateImageSignature(sourceFilePath);
        if (sigResult.IsFailure)
        {
            return Result<ImageImportResult>.Fail(sigResult.Error);
        }
        var mime = sigResult.Value;

        // 2. Compute SHA-256
        var sha256 = ComputeSha256(sourceFilePath);
        var fileInfo = new FileInfo(sourceFilePath);

        using var conn = _dbManager.CreateConnection();

        // 3. Duplicate check (T-15)
        using var dupCmd = conn.CreateCommand();
        dupCmd.CommandText = "SELECT wallpaper_id FROM wallpaper_files WHERE sha256 = @hash AND role = 'original' LIMIT 1;";
        dupCmd.Parameters.AddWithValue("@hash", sha256);
        var existingWpId = dupCmd.ExecuteScalar();
        if (existingWpId is long l)
        {
            var existingWp = _repository.GetById((int)l);
            if (existingWp != null)
            {
                return Result<ImageImportResult>.Ok(new ImageImportResult
                {
                    Wallpaper = existingWp,
                    IsDuplicate = true,
                    Sha256 = sha256
                });
            }
        }

        // 4. Register new wallpaper in SQLite
        var uid = Guid.NewGuid();
        var title = Path.GetFileNameWithoutExtension(sourceFilePath);
        var now = DateTimeOffset.UtcNow.ToString("o");

        using var tx = conn.BeginTransaction();
        try
        {
            using var insertWp = conn.CreateCommand();
            insertWp.Transaction = tx;
            insertWp.CommandText = """
                INSERT INTO wallpapers (uid, title, kind, engine_id, resource_class, resource_class_source, imported_at)
                VALUES (@uid, @title, 'image', 'static', 'low', 'measured', @imported_at);
                SELECT last_insert_rowid();
                """;
            insertWp.Parameters.AddWithValue("@uid", uid.ToString());
            insertWp.Parameters.AddWithValue("@title", title);
            insertWp.Parameters.AddWithValue("@imported_at", now);
            var newId = Convert.ToInt32(insertWp.ExecuteScalar());

            using var insertFile = conn.CreateCommand();
            insertFile.Transaction = tx;
            insertFile.CommandText = """
                INSERT INTO wallpaper_files (wallpaper_id, role, rel_path, sha256, size_bytes, mime, status)
                VALUES (@wpId, 'original', @relPath, @hash, @size, @mime, 'present');
                """;
            insertFile.Parameters.AddWithValue("@wpId", newId);
            insertFile.Parameters.AddWithValue("@relPath", Path.GetFullPath(sourceFilePath));
            insertFile.Parameters.AddWithValue("@hash", sha256);
            insertFile.Parameters.AddWithValue("@size", fileInfo.Length);
            insertFile.Parameters.AddWithValue("@mime", mime);
            insertFile.ExecuteNonQuery();

            using var insertSrc = conn.CreateCommand();
            insertSrc.Transaction = tx;
            insertSrc.CommandText = """
                INSERT INTO wallpaper_sources (wallpaper_id, acquired_via, creator, licence_name, licence_status)
                VALUES (@wpId, 'manual_import', @creator, @licence, 'user_entered');
                """;
            insertSrc.Parameters.AddWithValue("@wpId", newId);
            insertSrc.Parameters.AddWithValue("@creator", (object?)creator ?? DBNull.Value);
            insertSrc.Parameters.AddWithValue("@licence", (object?)licence ?? DBNull.Value);
            insertSrc.ExecuteNonQuery();

            tx.Commit();

            var loaded = _repository.GetById(newId);
            if (loaded == null)
            {
                return Result<ImageImportResult>.Fail(NovaErrorCode.InternalError, "Failed to load registered wallpaper.");
            }

            return Result<ImageImportResult>.Ok(new ImageImportResult
            {
                Wallpaper = loaded,
                IsDuplicate = false,
                Sha256 = sha256
            });
        }
        catch (Exception ex)
        {
            return Result<ImageImportResult>.Fail(NovaErrorCode.InternalError, $"Failed to import image: {ex.Message}");
        }
    }

    /// <summary>
    /// Step 6–10: Applies the static wallpaper to the target monitor and updates SQLite.
    /// In test mode (applyToShell = false), validates paths and persists state without touching live desktop.
    /// </summary>
    public Result ApplyWallpaper(int wallpaperId, string monitorKey, bool applyToShell = true, DesktopWallpaperPosition position = DesktopWallpaperPosition.Fill)
    {
        var wp = _repository.GetById(wallpaperId);
        if (wp == null)
        {
            return Result.Fail(NovaErrorCode.FileNotFound, $"Wallpaper ID {wallpaperId} not found.");
        }

        var imagePath = wp.PrimaryFile?.RelPath;
        if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath))
        {
            return Result.Fail(NovaErrorCode.FileNotFound, $"Wallpaper image file not found on disk: {imagePath}");
        }

        // Record current original wallpaper before replacing
        string? currentWallpaper = null;
        if (applyToShell)
        {
            var getResult = _desktopWallpaperService.GetWallpaper(monitorKey);
            if (getResult.IsSuccess && !string.IsNullOrWhiteSpace(getResult.Value))
            {
                currentWallpaper = getResult.Value;
            }
        }

        // Update database monitor assignment with previous wallpaper recorded
        using (var conn = _dbManager.CreateConnection())
        using (var tx = conn.BeginTransaction())
        {
            var now = DateTimeOffset.UtcNow.ToString("o");

            using var profCmd = conn.CreateCommand();
            profCmd.Transaction = tx;
            profCmd.CommandText = "INSERT OR IGNORE INTO monitor_profiles (monitor_key, last_seen_at) VALUES (@mon, @now);";
            profCmd.Parameters.AddWithValue("@mon", monitorKey);
            profCmd.Parameters.AddWithValue("@now", now);
            profCmd.ExecuteNonQuery();

            using var assignCmd = conn.CreateCommand();
            assignCmd.Transaction = tx;
            assignCmd.CommandText = """
                INSERT INTO monitor_assignments (monitor_key, wallpaper_id, mode, original_wallpaper_path, applied_at)
                VALUES (@mon, @id, 'single', @orig, @now)
                ON CONFLICT(monitor_key) DO UPDATE SET
                    wallpaper_id = @id,
                    mode = 'single',
                    original_wallpaper_path = COALESCE(original_wallpaper_path, @orig),
                    applied_at = @now;
                """;
            assignCmd.Parameters.AddWithValue("@mon", monitorKey);
            assignCmd.Parameters.AddWithValue("@id", wallpaperId);
            assignCmd.Parameters.AddWithValue("@orig", (object?)currentWallpaper ?? DBNull.Value);
            assignCmd.Parameters.AddWithValue("@now", now);
            assignCmd.ExecuteNonQuery();

            using var wpCmd = conn.CreateCommand();
            wpCmd.Transaction = tx;
            wpCmd.CommandText = "UPDATE wallpapers SET last_applied_at = @now WHERE id = @id;";
            wpCmd.Parameters.AddWithValue("@now", now);
            wpCmd.Parameters.AddWithValue("@id", wallpaperId);
            wpCmd.ExecuteNonQuery();

            tx.Commit();
        }

        // Step 7 & 8: Call IDesktopWallpaper if requested
        if (applyToShell)
        {
            _desktopWallpaperService.SetPosition(position);
            var applyResult = _desktopWallpaperService.SetWallpaper(monitorKey, imagePath);
            if (applyResult.IsFailure)
            {
                return applyResult;
            }
        }

        return Result.Ok();
    }

    /// <summary>
    /// Step 11: Restores the previous wallpaper recorded on first apply (L3 fallback).
    /// </summary>
    public Result RestorePreviousWallpaper(string monitorKey, bool applyToShell = true)
    {
        string? previousPath = null;
        using (var conn = _dbManager.CreateConnection())
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT original_wallpaper_path FROM monitor_assignments WHERE monitor_key = @mon;";
            cmd.Parameters.AddWithValue("@mon", monitorKey);
            var result = cmd.ExecuteScalar();
            if (result is string s && !string.IsNullOrWhiteSpace(s))
            {
                previousPath = s;
            }
        }

        if (string.IsNullOrWhiteSpace(previousPath) || !File.Exists(previousPath))
        {
            return Result.Fail(NovaErrorCode.FileNotFound, "No previous wallpaper path recorded for this monitor.");
        }

        if (applyToShell)
        {
            return _desktopWallpaperService.SetWallpaper(monitorKey, previousPath);
        }

        return Result.Ok();
    }

    public IReadOnlyList<DesktopMonitorInfo> GetAvailableMonitors()
    {
        return _desktopWallpaperService.GetMonitors();
    }
}
