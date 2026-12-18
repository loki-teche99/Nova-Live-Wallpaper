// Nova.Tests – SQLite Schema Migration and Settings Tests
using Nova.Library.Database;
using Nova.Library.Settings;
using Xunit;

namespace Nova.Tests;

public class DatabaseMigrationTests : IDisposable
{
    private readonly string _tempDbPath;
    private readonly DatabaseManager _dbManager;

    public DatabaseMigrationTests()
    {
        _tempDbPath = Path.Combine(Path.GetTempPath(), $"nova_test_{Guid.NewGuid():N}.db");
        _dbManager = new DatabaseManager(_tempDbPath);
    }

    [Fact]
    public void Initialize_CreatesAllTablesAndSeeds()
    {
        var result = _dbManager.Initialize();
        Assert.True(result.IsSuccess);

        using var conn = _dbManager.CreateConnection();
        using var cmd = conn.CreateCommand();

        // Check engines seeded
        cmd.CommandText = "SELECT COUNT(*) FROM engines;";
        var engineCount = Convert.ToInt32(cmd.ExecuteScalar());
        Assert.Equal(5, engineCount); // static, video, gif, web, native3d

        // Check power profiles seeded
        cmd.CommandText = "SELECT COUNT(*) FROM power_profiles;";
        var profileCount = Convert.ToInt32(cmd.ExecuteScalar());
        Assert.Equal(6, profileCount);

        // Check default website tiles seeded
        cmd.CommandText = "SELECT COUNT(*) FROM websites;";
        var websiteCount = Convert.ToInt32(cmd.ExecuteScalar());
        Assert.Equal(5, websiteCount);
    }

    [Fact]
    public async Task SettingsService_SavesAndLoadsValues()
    {
        _dbManager.Initialize();
        var settingsService = new SqliteSettingsService(_dbManager);

        var settings = await settingsService.LoadAsync();
        Assert.Equal("Dark", settings.Theme);

        settings.Theme = "Light";
        settings.PauseWhenBatteryPct = 20;
        await settingsService.SaveAsync(settings);

        var reloaded = await settingsService.LoadAsync();
        Assert.Equal("Light", reloaded.Theme);
        Assert.Equal(20, reloaded.PauseWhenBatteryPct);
    }

    public void Dispose()
    {
        _dbManager.Dispose();
        if (File.Exists(_tempDbPath))
        {
            try { File.Delete(_tempDbPath); } catch { }
        }
    }
}
