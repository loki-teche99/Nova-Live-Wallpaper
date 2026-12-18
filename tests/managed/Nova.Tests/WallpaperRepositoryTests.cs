// Nova.Tests – Wallpaper repository and sample catalog tests
// Blueprint: Section 13 – Local library, storage and database

using Nova.Core.Models;
using Nova.Library.Database;
using Xunit;

namespace Nova.Tests;

public sealed class WallpaperRepositoryTests : IDisposable
{
    private readonly string _tempDbPath;
    private readonly DatabaseManager _dbManager;
    private readonly WallpaperRepository _repository;

    public WallpaperRepositoryTests()
    {
        _tempDbPath = Path.Combine(Path.GetTempPath(), $"nova_repo_test_{Guid.NewGuid():N}.db");
        _dbManager = new DatabaseManager(_tempDbPath);
        var initResult = _dbManager.Initialize();
        Assert.True(initResult.IsSuccess);
        _repository = new WallpaperRepository(_dbManager);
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

    private void InsertTestWallpaper(int id, string title, string acquiredVia = "manual_import")
    {
        using var conn = _dbManager.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO wallpapers (id, uid, title, kind, engine_id, resource_class, resource_class_source, imported_at)
            VALUES (@id, @uid, @title, 'video', 'video', 'low', 'provisional', @imported);
            INSERT INTO wallpaper_sources (wallpaper_id, acquired_via, creator)
            VALUES (@id, @acquiredVia, 'Tester');
            """;
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@uid", Guid.NewGuid().ToString());
        cmd.Parameters.AddWithValue("@title", title);
        cmd.Parameters.AddWithValue("@imported", DateTimeOffset.UtcNow.ToString("o"));
        cmd.Parameters.AddWithValue("@acquiredVia", acquiredVia);
        cmd.ExecuteNonQuery();
    }

    [Fact]
    public void Catalog_IsCleanOnInitialize_NoSamplesSeeded()
    {
        var all = _repository.GetAll();
        Assert.Empty(all);

        var featured = _repository.GetFeatured();
        Assert.Empty(featured);
    }

    [Fact]
    public void EnsureSeeded_RemovesOldCatalogueSamples_PreservesUserMedia()
    {
        InsertTestWallpaper(1, "Old Demo Aurora", "catalogue");
        InsertTestWallpaper(2, "User Downloaded City", "browser");

        var seedRes = _repository.EnsureSeeded();
        Assert.True(seedRes.IsSuccess);

        var all = _repository.GetAll();
        Assert.Single(all);
        Assert.Equal("User Downloaded City", all[0].Title);
    }

    [Fact]
    public void GetFeatured_ReturnsExpectedSubset()
    {
        for (int i = 1; i <= 5; i++)
        {
            InsertTestWallpaper(i, $"User Wallpaper {i}");
        }

        var featured = _repository.GetFeatured(4);
        Assert.Equal(4, featured.Count);
    }

    [Fact]
    public void SetFavorite_TogglesFavoriteState()
    {
        InsertTestWallpaper(3, "Favorite Target");

        var item = _repository.GetById(3);
        Assert.NotNull(item);
        Assert.False(item.IsFavorite);

        _repository.SetFavorite(3, true);
        var updated = _repository.GetById(3);
        Assert.NotNull(updated);
        Assert.True(updated.IsFavorite);

        _repository.SetFavorite(3, false);
        var reverted = _repository.GetById(3);
        Assert.NotNull(reverted);
        Assert.False(reverted.IsFavorite);
    }

    [Fact]
    public void RecordApplied_UpdatesLastAppliedAndAssignments()
    {
        InsertTestWallpaper(2, "Apply Target");

        var beforeApplied = _repository.GetRecentlyApplied(5);
        Assert.Empty(beforeApplied);

        _repository.RecordApplied(2, @"\\.\DISPLAY1");

        var afterApplied = _repository.GetRecentlyApplied(5);
        Assert.Single(afterApplied);
        Assert.Equal(2, afterApplied[0].Id);
        Assert.NotNull(afterApplied[0].LastAppliedAt);
    }
}
