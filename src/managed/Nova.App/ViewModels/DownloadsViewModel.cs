// Nova.App – Downloads View Model
// Blueprint: Section 12 – Embedded browser and download manager, MVVM

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nova.App.Services;
using Nova.Contracts;
using Nova.Library.Services;

namespace Nova.App.ViewModels;

public sealed partial class DownloadsViewModel : ObservableObject
{
    private readonly IDownloadManager _downloadManager;
    private readonly ILibraryService? _libraryService;
    private readonly IWallpaperApplier? _wallpaperApplier;
    private readonly Microsoft.UI.Dispatching.DispatcherQueue? _dispatcherQueue;

    [ObservableProperty] public partial int ActiveCount { get; set; }
    [ObservableProperty] public partial int CompletedCount { get; set; }
    [ObservableProperty] public partial int FailedCount { get; set; }
    [ObservableProperty] public partial string SelectedFilter { get; set; } = "All";
    [ObservableProperty] public partial bool HasDownloads { get; set; }
    [ObservableProperty] public partial bool IsEmpty { get; set; } = true;
    [ObservableProperty] public partial bool IsApplying { get; set; }
    [ObservableProperty] public partial string StatusMessage { get; set; } = string.Empty;
    [ObservableProperty] public partial Microsoft.UI.Xaml.Controls.InfoBarSeverity StatusSeverity { get; set; } = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Informational;

    public ObservableCollection<DownloadItem> Downloads { get; } = new();

    public DownloadsViewModel(IDownloadManager downloadManager, ILibraryService? libraryService = null, IWallpaperApplier? wallpaperApplier = null)
    {
        _downloadManager = downloadManager;
        _libraryService = libraryService;
        _wallpaperApplier = wallpaperApplier;
        _dispatcherQueue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();

        _downloadManager.DownloadProgressUpdated += OnProgressUpdated;
        _downloadManager.DownloadStateChanged += OnStateChanged;

        LoadDownloads();
    }

    private void OnProgressUpdated(DownloadItem item)
    {
        void Update()
        {
            var existing = Downloads.FirstOrDefault(d => d.Uid == item.Uid);
            if (existing == null)
            {
                if (SelectedFilter == "All" || string.Equals(SelectedFilter, item.State, StringComparison.OrdinalIgnoreCase))
                {
                    Downloads.Insert(0, item);
                    HasDownloads = Downloads.Count > 0;
                    IsEmpty = !HasDownloads;
                }
            }
        }

        if (_dispatcherQueue != null && !_dispatcherQueue.HasThreadAccess)
        {
            _dispatcherQueue.TryEnqueue(Update);
        }
        else
        {
            Update();
        }
    }

    private void OnStateChanged(DownloadItem item)
    {
        void Update()
        {
            var existing = Downloads.FirstOrDefault(d => d.Uid == item.Uid);
            if (existing == null)
            {
                if (SelectedFilter == "All" || string.Equals(SelectedFilter, item.State, StringComparison.OrdinalIgnoreCase))
                {
                    Downloads.Insert(0, item);
                }
            }
            RecalculateCounts();
        }

        if (_dispatcherQueue != null && !_dispatcherQueue.HasThreadAccess)
        {
            _dispatcherQueue.TryEnqueue(Update);
        }
        else
        {
            Update();
        }
    }

    private void RecalculateCounts()
    {
        var fullList = _downloadManager.GetAllDownloads("All");
        ActiveCount = fullList.Count(d => d.State is "downloading" or "queued" or "starting" or "finalizing" or "validating" or "importing");
        CompletedCount = fullList.Count(d => d.State is "completed" or "ready");
        FailedCount = fullList.Count(d => d.State is "failed" or "interrupted" or "cancelled");

        HasDownloads = Downloads.Count > 0;
        IsEmpty = !HasDownloads;
    }

    public void LoadDownloads()
    {
        Downloads.Clear();
        var all = _downloadManager.GetAllDownloads(SelectedFilter);
        foreach (var item in all)
        {
            Downloads.Add(item);
        }

        RecalculateCounts();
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
        if (IsApplying) return;
        if (!item.CanImport)
        {
            StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Warning;
            StatusMessage = "Please wait for download to finish before applying.";
            return;
        }

        var cid = ApplyTrace.NewCorrelationId();
        ApplyTrace.Log("UI", "ApplyClicked", $"File: {item.FileName}", cid);
        ApplyTrace.Log("UI", "BusyFlagSet", null, cid);
        IsApplying = true;
        StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Informational;
        StatusMessage = $"Applying '{item.FileName}' as desktop wallpaper...";

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            ApplyTrace.Log("UI", "ApplyCommandStarted", $"File: {item.FileName}", cid);

            if (string.IsNullOrEmpty(item.StagingPath) || !File.Exists(item.StagingPath))
            {
                StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error;
                StatusMessage = "File not found on disk.";
                ApplyTrace.Log("UI", "ApplyCommandFinished", "FAIL: File not found", cid);
                return;
            }

            if (_libraryService != null)
            {
                var res = await _libraryService.ImportFileAsync(item.StagingPath);
                if (res.IsSuccess && _wallpaperApplier != null)
                {
                    var applyRes = await _wallpaperApplier.ApplyAsync(res.Value.Wallpaper.Id, null, cts.Token);
                    if (applyRes.IsSuccess)
                    {
                        bool isVideo = res.Value.Wallpaper.Kind == Nova.Core.Models.WallpaperKind.Video ||
                                       res.Value.Wallpaper.EngineId == "video" ||
                                       item.FileName.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase) ||
                                       item.FileName.EndsWith(".webm", StringComparison.OrdinalIgnoreCase) ||
                                       item.FileName.EndsWith(".mkv", StringComparison.OrdinalIgnoreCase);

                        StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Success;
                        StatusMessage = isVideo
                            ? $"Applied live video wallpaper '{item.FileName}' to desktop!"
                            : $"Applied photo wallpaper '{item.FileName}' to desktop!";
                        ApplyTrace.Log("UI", "ApplyCommandFinished", "SUCCESS", cid);
                    }
                    else
                    {
                        StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error;
                        StatusMessage = applyRes.Error.Message.StartsWith("Could not apply", StringComparison.OrdinalIgnoreCase)
                            ? applyRes.Error.Message
                            : $"Could not apply video: stage {applyRes.Error.Code} (code 0x80004005) - {applyRes.Error.Message}";
                        ApplyTrace.Log("UI", "ApplyCommandFinished", $"FAIL: {applyRes.Error.Message}", cid);
                    }
                    return;
                }
            }
            StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error;
            StatusMessage = "Could not apply video: stage IMPORT (code 0x80004005)";
            ApplyTrace.Log("UI", "ApplyCommandFinished", "FAIL: Import failed", cid);
        }
        catch (OperationCanceledException)
        {
            var msg = "Could not apply video: stage TIMEOUT (code 0x800705B4)";
            StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error;
            StatusMessage = msg;
            ApplyTrace.Log("UI", "ApplyCommandFinished", "FAIL: " + msg, cid);
            Serilog.Log.Error("ApplyDownloadedAsync timed out after 20s for '{File}'", item.FileName);
        }
        catch (Exception ex)
        {
            StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error;
            StatusMessage = $"Could not apply video: stage EXCEPTION (code 0x{ex.HResult:X8}) - {ex.Message}";
            ApplyTrace.Log("UI", "ApplyCommandFinished", $"FAIL: {ex.Message}", cid);
            Serilog.Log.Error(ex, "Unexpected exception in ApplyDownloadedAsync for '{File}'", item.FileName);
        }
        finally
        {
            IsApplying = false;
            ApplyTrace.Log("UI", "BusyFlagReleased", null, cid);
        }
    }
}
