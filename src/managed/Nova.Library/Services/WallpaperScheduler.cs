// Nova.Library – Wallpaper Scheduler & Dynamic Transitions Engine
// Blueprint: Section 13 – Playlists & Collections, Section 8 – Profiles, FR-22

using Nova.Core.Models;

namespace Nova.Library.Services;

public enum TimeOfDayPeriod
{
    Morning,    // 06:00 - 11:59
    Afternoon,  // 12:00 - 17:59
    Sunset,     // 18:00 - 20:59
    Night       // 21:00 - 05:59
}

public static class WallpaperScheduler
{
    public static TimeOfDayPeriod GetTimeOfDayPeriod(DateTime time)
    {
        return time.Hour switch
        {
            >= 6 and < 12 => TimeOfDayPeriod.Morning,
            >= 12 and < 18 => TimeOfDayPeriod.Afternoon,
            >= 18 and < 21 => TimeOfDayPeriod.Sunset,
            _ => TimeOfDayPeriod.Night
        };
    }

    public static PlaylistItem? GetNextPlaylistItem(
        PlaylistInfo playlist,
        int currentWallpaperId,
        DateTime currentTime,
        Random? rng = null)
    {
        if (playlist.Items == null || playlist.Items.Count == 0)
            return null;

        if (playlist.Items.Count == 1)
            return playlist.Items[0];

        switch (playlist.Mode)
        {
            case PlaylistMode.TimeOfDay:
            {
                var period = GetTimeOfDayPeriod(currentTime);
                int slotIndex = (int)period % playlist.Items.Count;
                return playlist.Items[slotIndex];
            }

            case PlaylistMode.Shuffle:
            {
                rng ??= Random.Shared;
                // Exclude current item from candidate pool if possible
                var candidates = playlist.Items.Where(i => i.WallpaperId != currentWallpaperId).ToList();
                if (candidates.Count == 0) candidates = playlist.Items;
                int chosen = rng.Next(candidates.Count);
                return candidates[chosen];
            }

            case PlaylistMode.Sequential:
            default:
            {
                int currentIndex = playlist.Items.FindIndex(i => i.WallpaperId == currentWallpaperId);
                if (currentIndex < 0)
                    return playlist.Items[0];

                int nextIndex = (currentIndex + 1) % playlist.Items.Count;
                return playlist.Items[nextIndex];
            }
        }
    }

    public static bool IsCycleDue(DateTime lastChangedTime, DateTime currentTime, int intervalMinutes)
    {
        if (intervalMinutes <= 0) intervalMinutes = 30;
        return (currentTime - lastChangedTime) >= TimeSpan.FromMinutes(intervalMinutes);
    }

    /// <summary>
    /// Evaluates whether a monitor's scheduled playlist is due for a wallpaper transition,
    /// and if so returns the next selected item.
    /// </summary>
    public static (bool IsDue, PlaylistItem? NextItem) EvaluateMonitorCycle(
        MonitorPlaylistState state,
        PlaylistInfo playlist,
        DateTime currentTime,
        Random? rng = null)
    {
        if (!IsCycleDue(state.LastChangedTime, currentTime, playlist.IntervalMinutes))
        {
            return (false, null);
        }

        var nextItem = GetNextPlaylistItem(playlist, state.CurrentWallpaperId, currentTime, rng);
        if (nextItem != null)
        {
            state.CurrentWallpaperId = nextItem.WallpaperId;
            state.LastChangedTime = currentTime;
        }

        return (true, nextItem);
    }
}

/// <summary>
/// State tracking for an individual monitor's active playlist cycle.
/// Supports independent multi-monitor intervals and mode execution.
/// </summary>
public sealed class MonitorPlaylistState
{
    public string MonitorKey { get; }
    public int PlaylistId { get; set; }
    public int CurrentWallpaperId { get; set; }
    public DateTime LastChangedTime { get; set; }

    public MonitorPlaylistState(string monitorKey, int playlistId, int currentWallpaperId, DateTime lastChangedTime)
    {
        MonitorKey = monitorKey;
        PlaylistId = playlistId;
        CurrentWallpaperId = currentWallpaperId;
        LastChangedTime = lastChangedTime;
    }
}
