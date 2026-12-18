// Nova.App – Downloads View Model
// Blueprint: Section 12 – Embedded browser and download manager, MVVM

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nova.App.Services;
using Nova.Library.Services;

namespace Nova.App.ViewModels;

public sealed partial class DownloadsViewModel : ObservableObject
{
    private readonly IDownloadManager _downloadManager;
    private readonly ILibraryService? _libraryService;
    private readonly IWallpaperApplier? _wallpaperApplier;

    [ObservableProperty] public partial int ActiveCount { get; set; }
    [ObservableProperty] public partial int CompletedCount { get; set; }
    [ObservableProperty] public partial int FailedCount { get; set; }
    [ObservableProperty] public partial string SelectedFilter { get; set; } = "All";
    [ObservableProperty] public partial bool HasDownloads { get; set; }
    [ObservableProperty] public partial bool IsEmpty { get; set; } = true;
    [ObservableProperty] public partial string StatusMessage { get; set; } = string.Empty;
    [ObservableProperty] public partial Microsoft.UI.Xaml.Controls.InfoBarSeverity StatusSeverity { get; set; } = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Informational;

    public ObservableCollection<DownloadItem> Downloads { get; } = new();

    public DownloadsViewModel(IDownloadManager downloadManager, ILibraryService? libraryService = null, IWallpaperApplier? wallpaperApplier = null)
    {
        _downloadManager = downloadManager;
        _libraryService = libraryService;
        _wallpaperApplier = wallpaperApplier;
        LoadDownloads();
    }

    public void LoadDownloads()
    {
        Downloads.Clear();
        var all = _downloadManager.GetAllDownloads(SelectedFilter);
        foreach (var item in all)
        {
            Downloads.Add(item);
        }

        var fullList = _downloadManager.GetAllDownloads("All");
        ActiveCount = fullList.Count(d => d.State == "downloading");
        CompletedCount = fullList.Count(d => d.State == "completed");
        FailedCount = fullList.Count(d => d.State is "failed" or "interrupted" or "cancelled");

        HasDownloads = Downloads.Count > 0;
        IsEmpty = !HasDownloads;
    }

    [RelayCommand]
    public void Filter(string state)
    {
        SelectedFilter = state;
        LoadDownloads();
    }

    [RelayCommand]
    public void DeleteDownload(DownloadItem item)
    {
        _downloadManager.DeleteDownload(item.Uid, deleteFile: true);
        Downloads.Remove(item);
        HasDownloads = Downloads.Count > 0;
        IsEmpty = !HasDownloads;
    }

    [RelayCommand]
    public async Task ImportToLibraryAsync(DownloadItem item)
    {
        try
        {
            if (_libraryService == null || string.IsNullOrEmpty(item.StagingPath) || !File.Exists(item.StagingPath))
            {
                StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error;
                StatusMessage = "Download file not found on disk.";
                return;
            }

            var res = await _libraryService.ImportFileAsync(item.StagingPath);
            if (res.IsSuccess)
            {
                StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Success;
                StatusMessage = $"Imported '{item.FileName}' into My Library!";
            }
            else
            {
                StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error;
                StatusMessage = $"Import failed: {res.Error}";
            }
        }
        catch (Exception ex)
        {
            StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error;
            StatusMessage = $"Import failed: {ex.Message}";
            Serilog.Log.Error(ex, "Unexpected exception in ImportToLibraryAsync for '{File}'", item.FileName);
        }
    }

    [RelayCommand]
    public async Task ApplyDownloadedAsync(DownloadItem item)
    {
        try
        {
            if (string.IsNullOrEmpty(item.StagingPath) || !File.Exists(item.StagingPath))
            {
                StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error;
                StatusMessage = "File not found on disk.";
                return;
            }

            if (_libraryService != null)
            {
                var res = await _libraryService.ImportFileAsync(item.StagingPath);
                if (res.IsSuccess && _wallpaperApplier != null)
                {
                    var applyRes = await _wallpaperApplier.ApplyAsync(res.Value.Wallpaper.Id);
                    if (applyRes.IsSuccess)
                    {
                        StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Success;
                        StatusMessage = $"Applied '{item.FileName}' as desktop wallpaper!";
                    }
                    else
                    {
                        StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error;
                        StatusMessage = $"[{applyRes.Error.Code}] Failed to apply: {applyRes.Error.Message}";
                    }
                    return;
                }
            }
            StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error;
            StatusMessage = "Could not apply download as wallpaper.";
        }
        catch (Exception ex)
        {
            StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error;
            StatusMessage = $"Failed to apply: {ex.Message}";
            Serilog.Log.Error(ex, "Unexpected exception in ApplyDownloadedAsync for '{File}'", item.FileName);
        }
    }
}
