// Nova.Library – Playlist Service
// Blueprint: Section 13 – Playlists & Collections, FR-22

using Microsoft.Data.Sqlite;
using Nova.Core;
using Nova.Core.Models;
using Nova.Library.Database;
using System.Text.Json;

namespace Nova.Library.Services;

public enum PlaylistMode
{
    Sequential,
    Shuffle,
    TimeOfDay
}

public sealed record PlaylistItem(int WallpaperId, int Position, Wallpaper? Wallpaper = null);

public sealed record PlaylistInfo(
    int Id,
    string Name,
    string Kind,
    PlaylistMode Mode,
    int IntervalMinutes,
    DateTime CreatedAt,
    List<PlaylistItem> Items);

public sealed class PlaylistService
{
    private readonly DatabaseManager _db;

    public PlaylistService(DatabaseManager db)
    {
        _db = db;
    }

    public Result<int> CreatePlaylist(string name, PlaylistMode mode = PlaylistMode.Sequential, int intervalMinutes = 30)
    {
        if (string.IsNullOrWhiteSpace(name))
            return Result<int>.Fail(NovaErrorCode.InternalError, "Playlist name cannot be empty");

        try
        {
            using var conn = _db.CreateConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO collections (name, kind, created_at)
                VALUES (@name, 'playlist', @created_at);
                SELECT last_insert_rowid();";
            cmd.Parameters.AddWithValue("@name", name.Trim());
            cmd.Parameters.AddWithValue("@created_at", DateTime.UtcNow.ToString("o"));

            var result = cmd.ExecuteScalar();
            var id = Convert.ToInt32(result);
            return Result<int>.Ok(id);
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
        {
            return Result<int>.Fail(NovaErrorCode.DuplicateDetected, $"A playlist named '{name}' already exists");
        }
        catch (Exception ex)
        {
            return Result<int>.Fail(NovaErrorCode.InternalError, $"Failed to create playlist: {ex.Message}");
        }
    }

    public Result<List<PlaylistInfo>> GetPlaylists()
    {
        try
        {
            using var conn = _db.CreateConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT id, name, kind, created_at FROM collections WHERE kind = 'playlist' ORDER BY name ASC;";

            var playlists = new List<PlaylistInfo>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var id = reader.GetInt32(0);
                var name = reader.GetString(1);
                var kind = reader.GetString(2);
                var createdAt = DateTime.Parse(reader.GetString(3));
                playlists.Add(new PlaylistInfo(id, name, kind, PlaylistMode.Sequential, 30, createdAt, new List<PlaylistItem>()));
            }

            // Populate items for each playlist
            for (int i = 0; i < playlists.Count; i++)
            {
                var items = GetPlaylistItemsInternal(conn, playlists[i].Id);
                playlists[i] = playlists[i] with { Items = items };
            }

            return Result<List<PlaylistInfo>>.Ok(playlists);
        }
        catch (Exception ex)
        {
            return Result<List<PlaylistInfo>>.Fail(NovaErrorCode.InternalError, $"Failed to retrieve playlists: {ex.Message}");
        }
    }

    public Result<PlaylistInfo> GetPlaylist(int id)
    {
        try
        {
            using var conn = _db.CreateConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT id, name, kind, created_at FROM collections WHERE id = @id AND kind = 'playlist';";
            cmd.Parameters.AddWithValue("@id", id);

            using var reader = cmd.ExecuteReader();
            if (!reader.Read())
                return Result<PlaylistInfo>.Fail(NovaErrorCode.FileNotFound, $"Playlist {id} not found");

            var name = reader.GetString(1);
            var kind = reader.GetString(2);
            var createdAt = DateTime.Parse(reader.GetString(3));
            var items = GetPlaylistItemsInternal(conn, id);

            return Result<PlaylistInfo>.Ok(new PlaylistInfo(id, name, kind, PlaylistMode.Sequential, 30, createdAt, items));
        }
        catch (Exception ex)
        {
            return Result<PlaylistInfo>.Fail(NovaErrorCode.InternalError, $"Failed to get playlist: {ex.Message}");
        }
    }

    public Result AddWallpaper(int playlistId, int wallpaperId, int position = -1)
    {
        try
        {
            using var conn = _db.CreateConnection();

            if (position < 0)
            {
                using var maxCmd = conn.CreateCommand();
                maxCmd.CommandText = "SELECT COALESCE(MAX(position), -1) + 1 FROM collection_items WHERE collection_id = @cid;";
                maxCmd.Parameters.AddWithValue("@cid", playlistId);
                position = Convert.ToInt32(maxCmd.ExecuteScalar());
            }

            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT OR REPLACE INTO collection_items (collection_id, wallpaper_id, position)
                VALUES (@cid, @wid, @pos);";
            cmd.Parameters.AddWithValue("@cid", playlistId);
            cmd.Parameters.AddWithValue("@wid", wallpaperId);
            cmd.Parameters.AddWithValue("@pos", position);
            cmd.ExecuteNonQuery();

            return Result.Ok();
        }
        catch (Exception ex)
        {
            return Result.Fail(NovaErrorCode.InternalError, $"Failed to add wallpaper to playlist: {ex.Message}");
        }
    }

    public Result RemoveWallpaper(int playlistId, int wallpaperId)
    {
        try
        {
            using var conn = _db.CreateConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM collection_items WHERE collection_id = @cid AND wallpaper_id = @wid;";
            cmd.Parameters.AddWithValue("@cid", playlistId);
            cmd.Parameters.AddWithValue("@wid", wallpaperId);
            cmd.ExecuteNonQuery();

            return Result.Ok();
        }
        catch (Exception ex)
        {
            return Result.Fail(NovaErrorCode.InternalError, $"Failed to remove wallpaper: {ex.Message}");
        }
    }

    public Result DeletePlaylist(int id)
    {
        try
        {
            using var conn = _db.CreateConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM collections WHERE id = @id AND kind = 'playlist';";
            cmd.Parameters.AddWithValue("@id", id);
            cmd.ExecuteNonQuery();

            return Result.Ok();
        }
        catch (Exception ex)
        {
            return Result.Fail(NovaErrorCode.InternalError, $"Failed to delete playlist: {ex.Message}");
        }
    }

    private static List<PlaylistItem> GetPlaylistItemsInternal(SqliteConnection conn, int playlistId)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT ci.wallpaper_id, ci.position, w.uid, w.title, w.kind
            FROM collection_items ci
            LEFT JOIN wallpapers w ON ci.wallpaper_id = w.id
            WHERE ci.collection_id = @cid
            ORDER BY ci.position ASC;";
        cmd.Parameters.AddWithValue("@cid", playlistId);

        var list = new List<PlaylistItem>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var wid = reader.GetInt32(0);
            var pos = reader.GetInt32(1);
            Wallpaper? wp = null;
            if (!reader.IsDBNull(2))
            {
                wp = new Wallpaper
                {
                    Id = wid,
                    Uid = Guid.Parse(reader.GetString(2)),
                    Title = reader.GetString(3),
                    Kind = Enum.TryParse<WallpaperKind>(reader.GetString(4), true, out var k) ? k : WallpaperKind.Image
                };
            }
            list.Add(new PlaylistItem(wid, pos, wp));
        }
        return list;
    }
}
