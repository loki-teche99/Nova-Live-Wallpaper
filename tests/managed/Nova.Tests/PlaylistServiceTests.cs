// Nova.Tests – Playlist & Scheduler Unit Tests
// Blueprint: Section 13 – Collections, FR-22

using Microsoft.Data.Sqlite;
using Nova.Core;
using Nova.Core.Models;
using Nova.Library.Database;
using Nova.Library.Services;
using Xunit;

namespace Nova.Tests;

public sealed class PlaylistServiceTests : IDisposable
{
    private readonly string _dbPath;
    private readonly DatabaseManager _db;
    private readonly PlaylistService _playlistService;

    public PlaylistServiceTests()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"nova_playlist_test_{Guid.NewGuid():N}.db");
        _db = new DatabaseManager(_dbPath);
        _db.Initialize();
        _playlistService = new PlaylistService(_db);
    }

    public void Dispose()
    {
        _db.Dispose();
        try
        {
            if (File.Exists(_dbPath)) File.Delete(_dbPath);
        }
        catch { }
    }

    [Fact]
    public void CreatePlaylist_ValidName_InsertsRecord()
    {
        var res = _playlistService.CreatePlaylist("Cyberpunk Vibe");
        Assert.True(res.IsSuccess);
        Assert.True(res.Value > 0);

        var listRes = _playlistService.GetPlaylists();
        Assert.True(listRes.IsSuccess);
        Assert.Contains(listRes.Value, p => p.Name == "Cyberpunk Vibe");
    }

    [Fact]
    public void CreatePlaylist_DuplicateName_ReturnsAlreadyExists()
    {
        _playlistService.CreatePlaylist("Favorites");
        var res = _playlistService.CreatePlaylist("Favorites");
        Assert.False(res.IsSuccess);
        Assert.Equal(NovaErrorCode.DuplicateDetected, res.Error.Code);
    }

    private void InsertTestWallpaper(int id, string title)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO wallpapers (id, uid, title, kind, engine_id, resource_class, resource_class_source, imported_at)
            VALUES (@id, @uid, @title, 'video', 'video', 'low', 'provisional', @imported);
            """;
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@uid", Guid.NewGuid().ToString());
        cmd.Parameters.AddWithValue("@title", title);
        cmd.Parameters.AddWithValue("@imported", DateTimeOffset.UtcNow.ToString("o"));
        cmd.ExecuteNonQuery();
    }

    [Fact]
    public void AddAndRemoveWallpaper_UpdatesPlaylistItems()
    {
        InsertTestWallpaper(1, "Test 1");
        InsertTestWallpaper(2, "Test 2");

        var createRes = _playlistService.CreatePlaylist("Dynamic Nature");
        int playlistId = createRes.Value;

        // Add wallpapers 1 and 2
        var addRes1 = _playlistService.AddWallpaper(playlistId, 1);
        Assert.True(addRes1.IsSuccess);

        var addRes2 = _playlistService.AddWallpaper(playlistId, 2);
        Assert.True(addRes2.IsSuccess);

        var getRes = _playlistService.GetPlaylist(playlistId);
        Assert.True(getRes.IsSuccess);
        Assert.Equal(2, getRes.Value.Items.Count);

        // Remove wallpaper 1
        var remRes = _playlistService.RemoveWallpaper(playlistId, 1);
        Assert.True(remRes.IsSuccess);

        var getRes2 = _playlistService.GetPlaylist(playlistId);
        Assert.Single(getRes2.Value.Items);
        Assert.Equal(2, getRes2.Value.Items[0].WallpaperId);
    }

    [Fact]
    public void DeletePlaylist_DeletesRecordAndCascadesItems()
    {
        var createRes = _playlistService.CreatePlaylist("Temporary");
        int playlistId = createRes.Value;
        _playlistService.AddWallpaper(playlistId, 1);

        var delRes = _playlistService.DeletePlaylist(playlistId);
        Assert.True(delRes.IsSuccess);

        var getRes = _playlistService.GetPlaylist(playlistId);
        Assert.False(getRes.IsSuccess);
        Assert.Equal(NovaErrorCode.FileNotFound, getRes.Error.Code);
    }

    [Fact]
    public void Scheduler_Sequential_CyclesThroughItems()
    {
        var playlist = new PlaylistInfo(
            Id: 1,
            Name: "Test",
            Kind: "playlist",
            Mode: PlaylistMode.Sequential,
            IntervalMinutes: 30,
            CreatedAt: DateTime.UtcNow,
            Items: new List<PlaylistItem>
            {
                new PlaylistItem(10, 0),
                new PlaylistItem(20, 1),
                new PlaylistItem(30, 2)
            }
        );

        var next1 = WallpaperScheduler.GetNextPlaylistItem(playlist, 10, DateTime.UtcNow);
        Assert.NotNull(next1);
        Assert.Equal(20, next1.WallpaperId);

        var next2 = WallpaperScheduler.GetNextPlaylistItem(playlist, 20, DateTime.UtcNow);
        Assert.NotNull(next2);
        Assert.Equal(30, next2.WallpaperId);

        var next3 = WallpaperScheduler.GetNextPlaylistItem(playlist, 30, DateTime.UtcNow);
        Assert.NotNull(next3);
        Assert.Equal(10, next3.WallpaperId);
    }

    [Theory]
    [InlineData(7, TimeOfDayPeriod.Morning, 0)]    // 07:00 -> Morning (slot 0)
    [InlineData(14, TimeOfDayPeriod.Afternoon, 1)] // 14:00 -> Afternoon (slot 1)
    [InlineData(19, TimeOfDayPeriod.Sunset, 2)]    // 19:00 -> Sunset (slot 2)
    [InlineData(23, TimeOfDayPeriod.Night, 3)]     // 23:00 -> Night (slot 3)
    [InlineData(2, TimeOfDayPeriod.Night, 3)]      // 02:00 -> Night (slot 3)
    public void Scheduler_TimeOfDay_SelectsPeriodCorrectly(int hour, TimeOfDayPeriod expectedPeriod, int expectedSlot)
    {
        var time = new DateTime(2026, 11, 23, hour, 15, 0);
        var period = WallpaperScheduler.GetTimeOfDayPeriod(time);
        Assert.Equal(expectedPeriod, period);

        var playlist = new PlaylistInfo(
            Id: 1,
            Name: "DayNight",
            Kind: "playlist",
            Mode: PlaylistMode.TimeOfDay,
            IntervalMinutes: 60,
            CreatedAt: DateTime.UtcNow,
            Items: new List<PlaylistItem>
            {
                new PlaylistItem(100, 0), // Morning
                new PlaylistItem(200, 1), // Afternoon
                new PlaylistItem(300, 2), // Sunset
                new PlaylistItem(400, 3)  // Night
            }
        );

        var next = WallpaperScheduler.GetNextPlaylistItem(playlist, 100, time);
        Assert.NotNull(next);
        Assert.Equal(playlist.Items[expectedSlot].WallpaperId, next.WallpaperId);
    }

    [Fact]
    public void Scheduler_Shuffle_SelectsValidCandidate()
    {
        var playlist = new PlaylistInfo(
            Id: 1,
            Name: "ShuffleList",
            Kind: "playlist",
            Mode: PlaylistMode.Shuffle,
            IntervalMinutes: 15,
            CreatedAt: DateTime.UtcNow,
            Items: new List<PlaylistItem>
            {
                new PlaylistItem(1, 0),
                new PlaylistItem(2, 1),
                new PlaylistItem(3, 2)
            }
        );

        var rng = new Random(42);
        var chosen = WallpaperScheduler.GetNextPlaylistItem(playlist, 1, DateTime.UtcNow, rng);
        Assert.NotNull(chosen);
        Assert.NotEqual(1, chosen.WallpaperId);
        Assert.Contains(chosen.WallpaperId, new[] { 2, 3 });
    }

    [Fact]
    public void Scheduler_IsCycleDue_RespectsInterval()
    {
        var start = new DateTime(2026, 11, 23, 10, 0, 0);
        var notDue = start.AddMinutes(15);
        var isDue = start.AddMinutes(31);

        Assert.False(WallpaperScheduler.IsCycleDue(start, notDue, 30));
        Assert.True(WallpaperScheduler.IsCycleDue(start, isDue, 30));
    }

    [Fact]
    public void Scheduler_MultiMonitor_EvaluatesCyclesIndependently()
    {
        var playlist = new PlaylistInfo(
            Id: 10,
            Name: "MultiMonList",
            Kind: "playlist",
            Mode: PlaylistMode.Sequential,
            IntervalMinutes: 20,
            CreatedAt: DateTime.UtcNow,
            Items: new List<PlaylistItem>
            {
                new PlaylistItem(100, 0),
                new PlaylistItem(200, 1),
                new PlaylistItem(300, 2)
            }
        );

        var baseTime = new DateTime(2026, 11, 23, 12, 0, 0);

        // Monitor 1 was changed 10 minutes ago -> not due
        var state1 = new MonitorPlaylistState(@"\\.\DISPLAY1", 10, 100, baseTime.AddMinutes(-10));
        var eval1 = WallpaperScheduler.EvaluateMonitorCycle(state1, playlist, baseTime);
        Assert.False(eval1.IsDue);
        Assert.Null(eval1.NextItem);
        Assert.Equal(100, state1.CurrentWallpaperId);

        // Monitor 2 was changed 25 minutes ago -> DUE for cycle
        var state2 = new MonitorPlaylistState(@"\\.\DISPLAY2", 10, 200, baseTime.AddMinutes(-25));
        var eval2 = WallpaperScheduler.EvaluateMonitorCycle(state2, playlist, baseTime);
        Assert.True(eval2.IsDue);
        Assert.NotNull(eval2.NextItem);
        Assert.Equal(300, eval2.NextItem.WallpaperId);
        Assert.Equal(300, state2.CurrentWallpaperId);
        Assert.Equal(baseTime, state2.LastChangedTime);
    }

    [Fact]
    public void Scheduler_RepeatedEvaluationWithoutInterval_DoesNotTriggerSameTransitionTwice()
    {
        var playlist = new PlaylistInfo(
            Id: 5,
            Name: "NoRepeatList",
            Kind: "playlist",
            Mode: PlaylistMode.Sequential,
            IntervalMinutes: 15,
            CreatedAt: DateTime.UtcNow,
            Items: new List<PlaylistItem>
            {
                new PlaylistItem(1, 0),
                new PlaylistItem(2, 1)
            }
        );

        var baseTime = new DateTime(2026, 11, 24, 10, 0, 0);
        var state = new MonitorPlaylistState(@"\\.\DISPLAY1", 5, 1, baseTime.AddMinutes(-20));

        // 1st evaluation: Due!
        var (due1, item1) = WallpaperScheduler.EvaluateMonitorCycle(state, playlist, baseTime);
        Assert.True(due1);
        Assert.NotNull(item1);
        Assert.Equal(2, item1.WallpaperId);
        Assert.Equal(2, state.CurrentWallpaperId);
        Assert.Equal(baseTime, state.LastChangedTime);

        // Immediate subsequent evaluation 5 seconds later: NOT due!
        var (due2, item2) = WallpaperScheduler.EvaluateMonitorCycle(state, playlist, baseTime.AddSeconds(5));
        Assert.False(due2);
        Assert.Null(item2);
        Assert.Equal(2, state.CurrentWallpaperId); // Preserved
    }

    [Fact]
    public void Scheduler_AutoPause_PreservesTiming_WithoutUnwantedAdvancement()
    {
        var playlist = new PlaylistInfo(
            Id: 7,
            Name: "PauseTimingList",
            Kind: "playlist",
            Mode: PlaylistMode.Sequential,
            IntervalMinutes: 30,
            CreatedAt: DateTime.UtcNow,
            Items: new List<PlaylistItem>
            {
                new PlaylistItem(10, 0),
                new PlaylistItem(20, 1)
            }
        );

        var startTime = new DateTime(2026, 11, 24, 14, 0, 0);
        var state = new MonitorPlaylistState(@"\\.\DISPLAY1", 7, 10, startTime);

        // 10 minutes later: user pauses / works in another app
        var pauseTime = startTime.AddMinutes(10);
        var (isDueDuringPause, _) = WallpaperScheduler.EvaluateMonitorCycle(state, playlist, pauseTime);
        Assert.False(isDueDuringPause, "Cycle must not advance prematurely during pause.");

        // 20 minutes later: still within interval (only 20m elapsed of 30m)
        var resumeTime = startTime.AddMinutes(20);
        var (isDueOnResume, _) = WallpaperScheduler.EvaluateMonitorCycle(state, playlist, resumeTime);
        Assert.False(isDueOnResume, "Cycle must not advance until full interval has elapsed.");
        Assert.Equal(10, state.CurrentWallpaperId);
    }
}
