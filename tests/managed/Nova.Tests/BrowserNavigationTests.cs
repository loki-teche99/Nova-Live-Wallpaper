// Nova.Tests – Built-in Browser Configured Website Tiles & Navigation Contract Tests
// Blueprint: Section 12 – Embedded browser and download manager, Task 5

using Nova.Library.Database;
using Xunit;

namespace Nova.Tests;

public sealed class BrowserNavigationTests : IDisposable
{
    private readonly string _tempDbPath;
    private readonly DatabaseManager _dbManager;

    public BrowserNavigationTests()
    {
        _tempDbPath = Path.Combine(Path.GetTempPath(), $"nova_browser_nav_{Guid.NewGuid():N}.db");
        _dbManager = new DatabaseManager(_tempDbPath);
        _dbManager.Initialize();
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

    [Theory]
    [InlineData("Pexels", "https://www.pexels.com")]
    [InlineData("Pixabay", "https://pixabay.com")]
    [InlineData("Wikimedia Commons", "https://commons.wikimedia.org")]
    [InlineData("Openverse", "https://openverse.org")]
    [InlineData("Poly Haven", "https://polyhaven.com")]
    public void SeededWebsites_HaveValidHttpsUrls(string name, string expectedExactUrl)
    {
        using var conn = _dbManager.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT url, licence_hint_url FROM websites WHERE name = @name;";
        cmd.Parameters.AddWithValue("@name", name);

        using var reader = cmd.ExecuteReader();
        Assert.True(reader.Read(), $"Website '{name}' must exist in seeded database.");

        var url = reader.GetString(0);
        var licenceHint = reader.GetString(1);

        Assert.Equal(expectedExactUrl, url);
        Assert.StartsWith("https://", url);
        Assert.StartsWith("https://", licenceHint);

        // Verify valid URI formation
        Assert.True(Uri.TryCreate(url, UriKind.Absolute, out var uri));
        Assert.Equal(Uri.UriSchemeHttps, uri.Scheme);
    }

    [Fact]
    public void AllConfiguredWebsites_Count_Equals_Five()
    {
        using var conn = _dbManager.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM websites WHERE hidden = 0 AND is_builtin = 1;";
        var count = Convert.ToInt32(cmd.ExecuteScalar());
        Assert.Equal(5, count);
    }
}
