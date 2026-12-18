// Nova.App – Home View Model
// Blueprint: Section 17.3 (screen 3) – Home dashboard, Section 6.5 – Wallpaper apply

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nova.App.Services;
using Nova.Contracts;
using Nova.Core.Desktop;
using Nova.Core.Models;
using Nova.Library.Database;
using Nova.Power;

namespace Nova.App.ViewModels;

public sealed partial class HomeViewModel : ObservableObject
{
    private readonly WallpaperRepository _repository;
    private readonly IDesktopWallpaperService _wallpaperService;
    private readonly IWallpaperApplier _wallpaperApplier;

    [ObservableProperty]
    public partial string CurrentWallpaperName { get; set; } = "None Applied";

    [ObservableProperty]
    public partial string CurrentProfile { get; set; } = "Idle (Standby)";

    [ObservableProperty]
    public partial string PowerSource { get; set; } = "AC Power";

    [ObservableProperty]
    public partial WallpaperCardViewModel? AppliedWallpaper { get; set; }

    [ObservableProperty]
    public partial bool HasAppliedWallpaper { get; set; }

    [ObservableProperty]
    public partial WallpaperCardViewModel? SelectedPreviewWallpaper { get; set; }

    [ObservableProperty]
    public partial bool HasRecentlyApplied { get; set; }

    [ObservableProperty]
    public partial bool HasFeaturedWallpapers { get; set; }

    [ObservableProperty]
    public partial bool HasUserMedia { get; set; }

    [ObservableProperty]
    public partial bool IsApplying { get; set; }

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Microsoft.UI.Xaml.Controls.InfoBarSeverity StatusSeverity { get; set; } = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Informational;

    // Honest performance metric displays (defaults to Unavailable until measured)
    [ObservableProperty]
    public partial string CpuMetricDisplay { get; set; } = "Unavailable";

    [ObservableProperty]
    public partial string GpuMetricDisplay { get; set; } = "Unavailable";

    [ObservableProperty]
    public partial string MemoryMetricDisplay { get; set; } = "Unavailable";

    [ObservableProperty]
    public partial string SessionMetricDisplay { get; set; } = "Idle";

    public ObservableCollection<WallpaperCardViewModel> FeaturedWallpapers { get; } = new();
    public ObservableCollection<WallpaperCardViewModel> RecentlyAppliedWallpapers { get; } = new();

    public HomeViewModel(
        WallpaperRepository repository,
        IDesktopWallpaperService wallpaperService,
        IWallpaperApplier wallpaperApplier)
    {
        _repository = repository;
        _wallpaperService = wallpaperService;
        _wallpaperApplier = wallpaperApplier;
        LoadData();
    }

    public void LoadData()
    {
        FeaturedWallpapers.Clear();
        RecentlyAppliedWallpapers.Clear();

        // 1. Query real power source
        var powerStatus = BatteryDetector.QueryStatus();
        if (powerStatus.HasValue)
        {
            PowerSource = powerStatus.Value.IsOnBattery
                ? $"Battery ({powerStatus.Value.BatteryPercentage ?? 0}%)"
                : "AC Power";
        }

        // 2. Query user library wallpapers (excluding demo/sample content)
        var userWallpapers = _repository.GetFeatured(10);
        foreach (var item in userWallpapers)
        {
            FeaturedWallpapers.Add(WallpaperCardViewModel.FromModel(item));
        }
        HasFeaturedWallpapers = FeaturedWallpapers.Count > 0;

        // 3. Query recently applied wallpapers
        var recent = _repository.GetRecentlyApplied(6);
        foreach (var item in recent)
        {
            RecentlyAppliedWallpapers.Add(WallpaperCardViewModel.FromModel(item));
        }
        HasRecentlyApplied = RecentlyAppliedWallpapers.Count > 0;

        // 4. Query currently applied wallpaper from monitor assignments
        var applied = _repository.GetCurrentlyApplied(@"\\.\DISPLAY1");
        if (applied != null)
        {
            AppliedWallpaper = WallpaperCardViewModel.FromModel(applied);
            HasAppliedWallpaper = true;
            CurrentWallpaperName = AppliedWallpaper.Title;
            SessionMetricDisplay = "Active Session";
            CurrentProfile = "Balanced";
        }
        else
        {
            AppliedWallpaper = null;
            HasAppliedWallpaper = false;
            CurrentWallpaperName = "None Applied";
            SessionMetricDisplay = "Idle (No Session)";
            CurrentProfile = "Idle (Standby)";
        }

        HasUserMedia = HasFeaturedWallpapers || HasRecentlyApplied || HasAppliedWallpaper;

        // 5. Default preview wallpaper to first available user wallpaper
        if (FeaturedWallpapers.Count > 0)
        {
            SelectedPreviewWallpaper = FeaturedWallpapers[0];
        }
        else
        {
            SelectedPreviewWallpaper = null;
        }
    }

    [RelayCommand]
    public void SelectPreview(WallpaperCardViewModel? card)
    {
        if (card != null)
        {
            SelectedPreviewWallpaper = card;
        }
    }

    [RelayCommand]
    public async Task ApplyWallpaperAsync(WallpaperCardViewModel? card)
    {
        if (card == null || IsApplying) return;
        var cid = ApplyTrace.NewCorrelationId();
        ApplyTrace.Log("UI", "ApplyClicked", $"Title: {card.Title}", cid);
        ApplyTrace.Log("UI", "BusyFlagSet", null, cid);
        IsApplying = true;
        StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Informational;
        StatusMessage = $"Applying '{card.Title}'...";

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            ApplyTrace.Log("UI", "ApplyCommandStarted", $"Title: {card.Title}", cid);
            var res = await _wallpaperApplier.ApplyAsync(card.Id, null, cts.Token);

            if (res.IsSuccess)
            {
                // Update state on real verified success
                AppliedWallpaper = card;
                HasAppliedWallpaper = true;
                CurrentWallpaperName = card.Title;
                StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Success;
                StatusMessage = $"Applied '{card.Title}' as desktop wallpaper";
                SessionMetricDisplay = "Active Session";
                CurrentProfile = "Balanced";

                // Refresh recently applied collection
                RecentlyAppliedWallpapers.Clear();
                var recent = _repository.GetRecentlyApplied(6);
                foreach (var item in recent)
                {
                    RecentlyAppliedWallpapers.Add(WallpaperCardViewModel.FromModel(item));
                }
                HasRecentlyApplied = RecentlyAppliedWallpapers.Count > 0;
                ApplyTrace.Log("UI", "ApplyCommandFinished", "SUCCESS", cid);
            }
            else
            {
                StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error;
                StatusMessage = res.Error.Message.StartsWith("Could not apply", StringComparison.OrdinalIgnoreCase)
                    ? res.Error.Message
                    : $"Could not apply video: stage {res.Error.Code} (code 0x80004005) - {res.Error.Message}";
                ApplyTrace.Log("UI", "ApplyCommandFinished", $"FAIL: {res.Error.Message}", cid);
            }
        }
        catch (OperationCanceledException)
        {
            var msg = "Could not apply video: stage TIMEOUT (code 0x800705B4)";
            StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error;
            StatusMessage = msg;
            ApplyTrace.Log("UI", "ApplyCommandFinished", "FAIL: " + msg, cid);
            Serilog.Log.Error("HomeViewModel.ApplyWallpaperAsync timed out after 20s for '{Title}'", card.Title);
        }
        catch (Exception ex)
        {
            StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error;
            StatusMessage = $"Could not apply video: stage EXCEPTION (code 0x{ex.HResult:X8}) - {ex.Message}";
            ApplyTrace.Log("UI", "ApplyCommandFinished", $"FAIL: {ex.Message}", cid);
            Serilog.Log.Error(ex, "Unexpected error in HomeViewModel.ApplyWallpaperAsync for '{Title}'", card.Title);
        }
        finally
        {
            IsApplying = false;
            ApplyTrace.Log("UI", "BusyFlagReleased", null, cid);
        }
    }

    [RelayCommand]
    public async Task StopWallpaperAsync()
    {
        try
        {
            StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Informational;
            StatusMessage = "Stopping desktop wallpaper...";
            var res = await _wallpaperApplier.StopAsync();
            AppliedWallpaper = null;
            HasAppliedWallpaper = false;
            CurrentWallpaperName = "None Applied";
            SessionMetricDisplay = "Idle (No Session)";
            CurrentProfile = "Idle (Standby)";
            if (res.IsSuccess)
            {
                StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Informational;
                StatusMessage = "Live wallpaper stopped.";
            }
            else
            {
                StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error;
                StatusMessage = res.Error.Message.StartsWith("Could not apply", StringComparison.OrdinalIgnoreCase)
                    ? res.Error.Message
                    : $"[{res.Error.Code}] {res.Error.Message}";
            }
        }
        catch (Exception ex)
        {
            StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error;
            StatusMessage = $"Failed to stop wallpaper: {ex.Message}";
            Serilog.Log.Error(ex, "Unexpected error in HomeViewModel.StopWallpaperAsync");
        }
    }

    public void StopWallpaper()
    {
        _ = StopWallpaperAsync();
    }

    public void ApplyWallpaper(WallpaperCardViewModel? card)
    {
        _ = ApplyWallpaperAsync(card);
    }

    [RelayCommand]
    public void ToggleFavorite(WallpaperCardViewModel? card)
    {
        if (card == null) return;
        card.IsFavorite = !card.IsFavorite;
        _repository.SetFavorite(card.Id, card.IsFavorite);
    }
}
