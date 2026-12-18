// Nova.Library – SQLite implementation of ISettingsService
// Blueprint: Section 13.3 (user_preferences table)

using Microsoft.Data.Sqlite;
using Nova.Core.Settings;
using Nova.Library.Database;
using System.Text.Json;

namespace Nova.Library.Settings;

public sealed class SqliteSettingsService : ISettingsService
{
    private readonly DatabaseManager _dbManager;
    private static readonly JsonSerializerOptions _jsonOptions = new() { PropertyNameCaseInsensitive = true };

    public SqliteSettingsService(DatabaseManager dbManager)
    {
        _dbManager = dbManager;
    }

    public async Task<AppSettings> LoadAsync(CancellationToken ct = default)
    {
        var settings = new AppSettings();
        using var conn = _dbManager.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT key, value_json FROM user_preferences;";

        using var reader = await cmd.ExecuteReaderAsync(ct);
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        while (await reader.ReadAsync(ct))
        {
            var key = reader.GetString(0);
            var val = reader.GetString(1);
            dict[key] = val;
        }

        if (dict.TryGetValue("theme", out var theme)) settings.Theme = theme;
        if (dict.TryGetValue("accent_source", out var accent)) settings.AccentSource = accent;
        if (dict.TryGetValue("animation_intensity", out var animStr) && double.TryParse(animStr, out var anim)) settings.AnimationIntensity = anim;
        if (dict.TryGetValue("library_root_path", out var libPath)) settings.LibraryRootPath = libPath;
        if (dict.TryGetValue("library_setup_complete", out var lscStr) && bool.TryParse(lscStr, out var lsc)) settings.LibrarySetupComplete = lsc;
        if (dict.TryGetValue("start_with_windows", out var swwStr) && bool.TryParse(swwStr, out var sww)) settings.StartWithWindows = sww;
        if (dict.TryGetValue("minimize_to_tray", out var mttStr) && bool.TryParse(mttStr, out var mtt)) settings.MinimizeToTrayOnClose = mtt;
        if (dict.TryGetValue("pause_on_fullscreen", out var pofStr) && bool.TryParse(pofStr, out var pof)) settings.PauseOnFullscreen = pof;
        if (dict.TryGetValue("pause_below", out var pbStr) && int.TryParse(pbStr, out var pb)) settings.PauseWhenBatteryPct = pb;
        if (dict.TryGetValue("eco_below", out var ebStr) && int.TryParse(ebStr, out var eb)) settings.EcoWhenBatteryPct = eb;
        if (dict.TryGetValue("reduce_below", out var rbStr) && int.TryParse(rbStr, out var rb)) settings.ReduceWhenBatteryPct = rb;

        return settings;
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken ct = default)
    {
        using var conn = _dbManager.CreateConnection();
        using var tx = conn.BeginTransaction();

        async Task Upsert(string key, string value)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO user_preferences (key, value_json)
                VALUES ($key, $val)
                ON CONFLICT(key) DO UPDATE SET value_json = excluded.value_json;
                """;
            cmd.Parameters.AddWithValue("$key", key);
            cmd.Parameters.AddWithValue("$val", value);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        await Upsert("theme", settings.Theme);
        await Upsert("accent_source", settings.AccentSource);
        await Upsert("animation_intensity", settings.AnimationIntensity.ToString());
        await Upsert("library_root_path", settings.LibraryRootPath);
        await Upsert("library_setup_complete", settings.LibrarySetupComplete.ToString());
        await Upsert("start_with_windows", settings.StartWithWindows.ToString());
        await Upsert("minimize_to_tray", settings.MinimizeToTrayOnClose.ToString());
        await Upsert("pause_on_fullscreen", settings.PauseOnFullscreen.ToString());
        await Upsert("pause_below", settings.PauseWhenBatteryPct.ToString());
        await Upsert("eco_below", settings.EcoWhenBatteryPct.ToString());
        await Upsert("reduce_below", settings.ReduceWhenBatteryPct.ToString());

        await tx.CommitAsync(ct);
    }

    public async Task<T?> GetAsync<T>(string key, T? defaultValue = default, CancellationToken ct = default)
    {
        using var conn = _dbManager.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT value_json FROM user_preferences WHERE key = $key;";
        cmd.Parameters.AddWithValue("$key", key);

        var result = await cmd.ExecuteScalarAsync(ct);
        if (result is string json)
        {
            try
            {
                return JsonSerializer.Deserialize<T>(json, _jsonOptions);
            }
            catch
            {
                return defaultValue;
            }
        }
        return defaultValue;
    }

    public async Task SetAsync<T>(string key, T value, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(value, _jsonOptions);
        using var conn = _dbManager.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO user_preferences (key, value_json)
            VALUES ($key, $json)
            ON CONFLICT(key) DO UPDATE SET value_json = excluded.value_json;
            """;
        cmd.Parameters.AddWithValue("$key", key);
        cmd.Parameters.AddWithValue("$json", json);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
