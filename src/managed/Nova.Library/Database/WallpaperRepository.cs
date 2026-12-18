// Nova.Library – Wallpaper Repository
// Blueprint: Section 13 – Local library, storage and database

using Microsoft.Data.Sqlite;
using Nova.Core;
using Nova.Core.Models;
using Nova.Library.Models;

namespace Nova.Library.Database;

public sealed class WallpaperRepository
{
    private readonly DatabaseManager _dbManager;

    public WallpaperRepository(DatabaseManager dbManager)
    {
        _dbManager = dbManager;
    }

    /// <summary>
    /// Ensures clean user database without pre-populating sample demo wallpapers.
    /// Safely cleans up sample catalogue wallpapers from existing databases without touching user media.
    /// </summary>
    public Result EnsureSeeded()
    {
        try
        {
            using var conn = _dbManager.CreateConnection();
            using var cleanupCmd = conn.CreateCommand();
            cleanupCmd.CommandText = """
                UPDATE wallpapers
                SET removed_at = CURRENT_TIMESTAMP
                WHERE id IN (
                    SELECT wallpaper_id FROM wallpaper_sources
                    WHERE LOWER(acquired_via) IN ('catalogue', 'sample')
                ) AND removed_at IS NULL;
                """;
            cleanupCmd.ExecuteNonQuery();

            return Result.Ok();
        }
        catch (Exception ex)
        {
            return Result.Fail(NovaErrorCode.InternalError, $"Failed to initialize database: {ex.Message}");
        }
    }

    private static void RepairSamplePaths(SqliteConnection conn)
    {
        try
        {
            var updates = new (string OldPath, string NewPath, string NewEngine, string NewKind)[]
            {
                ("samples/cyberpunk-megacity.mp4", "samples/cyberpunk-city/city.mp4", "video", "video"),
                ("samples/deep-space-nebula.mp4", "samples/cyberpunk-rain/rain.mp4", "video", "video"),
                ("samples/tokyo-twilight.mp4", "samples/cyberpunk-city/city.mp4", "video", "video"),
                ("samples/misty-pine-forest.png", "samples/neon-sunset/sunset.png", "static", "image"),
                ("samples/quantum-fluid/index.html", "packages/web-runtime/webgl-fluid.html", "web", "interactive"),
                ("samples/solar-flare.mp4", "packages/web-runtime/generative-stars.html", "web", "interactive"),
                ("samples/synthwave-sunset.gif", "packages/web-runtime/audio-visualizer.html", "web", "interactive"),
                ("samples/glacier-lagoon.jpg", "samples/neon-sunset/sunset.png", "static", "image"),
                ("samples/shinto-torii.glb", "packages/web-runtime/index.html", "web", "interactive"),
            };

            foreach (var (oldPath, newPath, newEngine, newKind) in updates)
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "UPDATE wallpaper_files SET rel_path = @newPath WHERE rel_path = @oldPath;";
                cmd.Parameters.AddWithValue("@newPath", newPath);
                cmd.Parameters.AddWithValue("@oldPath", oldPath);
                var affected = cmd.ExecuteNonQuery();

                if (affected > 0)
                {
                    using var updateWp = conn.CreateCommand();
                    updateWp.CommandText = "UPDATE wallpapers SET engine_id = @engine, kind = @kind WHERE id IN (SELECT wallpaper_id FROM wallpaper_files WHERE rel_path = @newPath);";
                    updateWp.Parameters.AddWithValue("@engine", newEngine);
                    updateWp.Parameters.AddWithValue("@kind", newKind);
                    updateWp.ExecuteNonQuery();
                }
            }
        }
        catch
        {
            // Best effort repair
        }
    }

    /// <summary>
    /// Gets all active wallpapers matching optional query and category filters.
    /// </summary>
    public IReadOnlyList<Wallpaper> GetAll(string? searchQuery = null, WallpaperKind? kind = null, bool favoritesOnly = false)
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

        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            sql += " AND (w.title LIKE @query OR s.creator LIKE @query OR s.attribution_text LIKE @query)";
            cmd.Parameters.AddWithValue("@query", $"%{searchQuery.Trim()}%");
        }

        if (kind.HasValue)
        {
            sql += " AND w.kind = @kind";
            cmd.Parameters.AddWithValue("@kind", kind.Value.ToString().ToLowerInvariant());
        }

        if (favoritesOnly)
        {
            sql += " AND fav.wallpaper_id IS NOT NULL";
        }

        sql += " ORDER BY w.last_applied_at DESC, w.imported_at DESC;";
        cmd.CommandText = sql;

        var list = new List<Wallpaper>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(ReadWallpaperRow(reader));
        }

        return list;
    }

    /// <summary>
    /// Gets a single wallpaper by its ID.
    /// </summary>
    public Wallpaper? GetById(int id)
    {
        using var conn = _dbManager.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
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
            WHERE w.id = @id AND w.removed_at IS NULL;
            """;
        cmd.Parameters.AddWithValue("@id", id);

        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadWallpaperRow(reader) : null;
    }

    /// <summary>
    /// Gets a single wallpaper by its UID.
    /// </summary>
    public Wallpaper? GetByUid(Guid uid)
    {
        using var conn = _dbManager.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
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
            WHERE w.uid = @uid AND w.removed_at IS NULL;
            """;
        cmd.Parameters.AddWithValue("@uid", uid.ToString());

        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadWallpaperRow(reader) : null;
    }

    /// <summary>
    /// Gets recently applied wallpapers.
    /// </summary>
    public IReadOnlyList<Wallpaper> GetRecentlyApplied(int limit = 6)
    {
        using var conn = _dbManager.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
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
            WHERE w.removed_at IS NULL AND w.last_applied_at IS NOT NULL
            ORDER BY w.last_applied_at DESC
            LIMIT @limit;
            """;
        cmd.Parameters.AddWithValue("@limit", limit);

        var list = new List<Wallpaper>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(ReadWallpaperRow(reader));
        }

        return list;
    }

    /// <summary>
    /// Gets featured user wallpapers for showcase sections. Excludes demo/sample wallpapers.
    /// </summary>
    public IReadOnlyList<Wallpaper> GetFeatured(int limit = 6)
    {
        using var conn = _dbManager.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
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
              AND (s.acquired_via IS NULL OR LOWER(s.acquired_via) NOT IN ('catalogue', 'sample'))
            ORDER BY w.id DESC
            LIMIT @limit;
            """;
        cmd.Parameters.AddWithValue("@limit", limit);

        var list = new List<Wallpaper>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(ReadWallpaperRow(reader));
        }

        return list;
    }

    /// <summary>
    /// Gets the wallpaper currently applied to the target monitor (or any monitor).
    /// Returns null if no wallpaper has been applied yet.
    /// </summary>
    public Wallpaper? GetCurrentlyApplied(string? monitorKey = null)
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
            FROM monitor_assignments a
            JOIN wallpapers w ON w.id = a.wallpaper_id
            LEFT JOIN wallpaper_files f ON f.wallpaper_id = w.id AND f.role = 'original'
            LEFT JOIN wallpaper_sources s ON s.wallpaper_id = w.id
            LEFT JOIN favorites fav ON fav.wallpaper_id = w.id
            WHERE w.removed_at IS NULL
            """;

        if (!string.IsNullOrEmpty(monitorKey))
        {
            sql += " AND a.monitor_key = @mon";
            cmd.Parameters.AddWithValue("@mon", monitorKey);
        }

        sql += " ORDER BY a.applied_at DESC LIMIT 1;";
        cmd.CommandText = sql;

        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadWallpaperRow(reader) : null;
    }

    /// <summary>
    /// Toggles or sets the favorite state of a wallpaper.
    /// </summary>
    public void SetFavorite(int wallpaperId, bool isFavorite)
    {
        using var conn = _dbManager.CreateConnection();
        using var cmd = conn.CreateCommand();
        if (isFavorite)
        {
            cmd.CommandText = "INSERT OR IGNORE INTO favorites (wallpaper_id, added_at) VALUES (@id, @now);";
            cmd.Parameters.AddWithValue("@id", wallpaperId);
            cmd.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToString("o"));
        }
        else
        {
            cmd.CommandText = "DELETE FROM favorites WHERE wallpaper_id = @id;";
            cmd.Parameters.AddWithValue("@id", wallpaperId);
        }
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Updates last_applied_at timestamp and records monitor assignment.
    /// </summary>
    public void RecordApplied(int wallpaperId, string monitorKey, string mode = "single")
    {
        using var conn = _dbManager.CreateConnection();
        using var tx = conn.BeginTransaction();

        var now = DateTimeOffset.UtcNow.ToString("o");

        using var wpCmd = conn.CreateCommand();
        wpCmd.Transaction = tx;
        wpCmd.CommandText = "UPDATE wallpapers SET last_applied_at = @now WHERE id = @id;";
        wpCmd.Parameters.AddWithValue("@now", now);
        wpCmd.Parameters.AddWithValue("@id", wallpaperId);
        wpCmd.ExecuteNonQuery();

        using var profCmd = conn.CreateCommand();
        profCmd.Transaction = tx;
        profCmd.CommandText = "INSERT OR IGNORE INTO monitor_profiles (monitor_key, last_seen_at) VALUES (@mon, @now);";
        profCmd.Parameters.AddWithValue("@mon", monitorKey);
        profCmd.Parameters.AddWithValue("@now", now);
        profCmd.ExecuteNonQuery();

        using var assignCmd = conn.CreateCommand();
        assignCmd.Transaction = tx;
        assignCmd.CommandText = """
            INSERT INTO monitor_assignments (monitor_key, wallpaper_id, mode, applied_at)
            VALUES (@mon, @id, @mode, @now)
            ON CONFLICT(monitor_key) DO UPDATE SET
                wallpaper_id = @id,
                mode = @mode,
                applied_at = @now;
            """;
        assignCmd.Parameters.AddWithValue("@mon", monitorKey);
        assignCmd.Parameters.AddWithValue("@id", wallpaperId);
        assignCmd.Parameters.AddWithValue("@mode", mode);
        assignCmd.Parameters.AddWithValue("@now", now);
        assignCmd.ExecuteNonQuery();

        tx.Commit();
    }

    public void ClearAssignment(string monitorKey)
    {
        using var conn = _dbManager.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM monitor_assignments WHERE monitor_key = @mon;";
        cmd.Parameters.AddWithValue("@mon", monitorKey);
        cmd.ExecuteNonQuery();
    }

    public static Wallpaper ReadWallpaperRow(SqliteDataReader r)
    {
        var kindStr = r.GetString(r.GetOrdinal("kind"));
        var kind = Enum.TryParse<WallpaperKind>(kindStr, true, out var k) ? k : WallpaperKind.Image;

        var rcStr = r.IsDBNull(r.GetOrdinal("resource_class")) ? "medium" : r.GetString(r.GetOrdinal("resource_class"));
        var resClass = Enum.TryParse<ResourceClass>(rcStr, true, out var rc) ? rc : ResourceClass.Medium;

        var rcsStr = r.IsDBNull(r.GetOrdinal("resource_class_source")) ? "provisional" : r.GetString(r.GetOrdinal("resource_class_source"));
        var resClassSrc = Enum.TryParse<ResourceClassSource>(rcsStr, true, out var rcs) ? rcs : ResourceClassSource.Provisional;

        var wp = new Wallpaper
        {
            Id = r.GetInt32(r.GetOrdinal("id")),
            Uid = Guid.Parse(r.GetString(r.GetOrdinal("uid"))),
            Title = r.GetString(r.GetOrdinal("title")),
            Kind = kind,
            EngineId = r.GetString(r.GetOrdinal("engine_id")),
            ResourceClass = resClass,
            ResourceClassSource = resClassSrc,
            ImportedAt = DateTimeOffset.Parse(r.GetString(r.GetOrdinal("imported_at"))),
            LastAppliedAt = r.IsDBNull(r.GetOrdinal("last_applied_at")) ? null : DateTimeOffset.Parse(r.GetString(r.GetOrdinal("last_applied_at"))),
            IsFavorite = r.GetInt32(r.GetOrdinal("is_favorite")) == 1
        };

        if (!r.IsDBNull(r.GetOrdinal("file_id")))
        {
            wp.PrimaryFile = new WallpaperFile
            {
                Id = r.GetInt32(r.GetOrdinal("file_id")),
                WallpaperId = wp.Id,
                Role = r.GetString(r.GetOrdinal("role")),
                RelPath = r.GetString(r.GetOrdinal("rel_path")),
                Sha256 = r.GetString(r.GetOrdinal("sha256")),
                SizeBytes = r.GetInt64(r.GetOrdinal("size_bytes")),
                Mime = r.IsDBNull(r.GetOrdinal("mime")) ? null : r.GetString(r.GetOrdinal("mime")),
                Width = r.IsDBNull(r.GetOrdinal("width")) ? null : r.GetInt32(r.GetOrdinal("width")),
                Height = r.IsDBNull(r.GetOrdinal("height")) ? null : r.GetInt32(r.GetOrdinal("height")),
                FpsNum = r.IsDBNull(r.GetOrdinal("fps_num")) ? null : r.GetInt32(r.GetOrdinal("fps_num")),
                FpsDen = r.IsDBNull(r.GetOrdinal("fps_den")) ? null : r.GetInt32(r.GetOrdinal("fps_den")),
                DurationMs = r.IsDBNull(r.GetOrdinal("duration_ms")) ? null : r.GetInt32(r.GetOrdinal("duration_ms")),
                Codec = r.IsDBNull(r.GetOrdinal("codec")) ? null : r.GetString(r.GetOrdinal("codec")),
                Bitrate = r.IsDBNull(r.GetOrdinal("bitrate")) ? null : r.GetInt32(r.GetOrdinal("bitrate")),
                HasAudio = r.IsDBNull(r.GetOrdinal("has_audio")) ? null : r.GetInt32(r.GetOrdinal("has_audio")) == 1,
                Status = r.GetString(r.GetOrdinal("status"))
            };
        }

        if (!r.IsDBNull(r.GetOrdinal("acquired_via")))
        {
            wp.Source = new WallpaperSource
            {
                WallpaperId = wp.Id,
                AcquiredVia = r.GetString(r.GetOrdinal("acquired_via")),
                Creator = r.IsDBNull(r.GetOrdinal("creator")) ? null : r.GetString(r.GetOrdinal("creator")),
                LicenceName = r.IsDBNull(r.GetOrdinal("licence_name")) ? null : r.GetString(r.GetOrdinal("licence_name")),
                AttributionText = r.IsDBNull(r.GetOrdinal("attribution_text")) ? null : r.GetString(r.GetOrdinal("attribution_text")),
                LicenceStatus = r.GetString(r.GetOrdinal("licence_status"))
            };
        }

        return wp;
    }
}
