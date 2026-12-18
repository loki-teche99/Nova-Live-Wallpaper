// Nova.App – Library View Model
// Blueprint: Section 13 – Local library, MVVM, CommunityToolkit

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nova.App.Services;
using Nova.Contracts;
using Nova.Core.Desktop;
using Nova.Library.Database;
using Nova.Library.Services;

namespace Nova.App.ViewModels;

public sealed partial class LibraryViewModel : ObservableObject
{
    private readonly ILibraryService _libraryService;
    private readonly WallpaperRepository _repository;
    private readonly IDesktopWallpaperService _desktopWallpaperService;
    private readonly IWallpaperApplier _wallpaperApplier;

    [ObservableProperty] public partial int TotalWallpapers { get; set; }
    [ObservableProperty] public partial string SearchQuery { get; set; } = string.Empty;
    [ObservableProperty] public partial string SelectedCategory { get; set; } = "All";
    [ObservableProperty] public partial bool IsLoading { get; set; }
    [ObservableProperty] public partial bool HasWallpapers { get; set; }
    [ObservableProperty] public partial bool IsEmpty { get; set; } = true;
    [ObservableProperty] public partial bool IsApplying { get; set; }
    [ObservableProperty] public partial string StatusMessage { get; set; } = string.Empty;
    [ObservableProperty] public partial Microsoft.UI.Xaml.Controls.InfoBarSeverity StatusSeverity { get; set; } = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Informational;

    public ObservableCollection<WallpaperCardViewModel> Wallpapers { get; } = new();

    public LibraryViewModel(
        ILibraryService libraryService,
        WallpaperRepository repository,
        IDesktopWallpaperService desktopWallpaperService,
        IWallpaperApplier wallpaperApplier)
    {
        _libraryService = libraryService;
        _repository = repository;
        _desktopWallpaperService = desktopWallpaperService;
        _wallpaperApplier = wallpaperApplier;

        LoadWallpapers();
    }

    public void LoadWallpapers()
    {
        IsLoading = true;
        Wallpapers.Clear();

        bool favOnly = SelectedCategory == "Favorites";
        bool recOnly = SelectedCategory == "Recent";
        string? cat = (SelectedCategory is "All" or "Favorites" or "Recent") ? null : SelectedCategory;

        var items = _libraryService.GetWallpapers(
            category: cat,
            searchQuery: SearchQuery,
            favoritesOnly: favOnly,
            recentOnly: recOnly);

        foreach (var item in items)
        {
            Wallpapers.Add(WallpaperCardViewModel.FromModel(item));
        }

        TotalWallpapers = Wallpapers.Count;
        HasWallpapers = Wallpapers.Count > 0;
        IsEmpty = !HasWallpapers;
        IsLoading = false;
    }

    [RelayCommand]
    public void SelectCategory(string category)
    {
        SelectedCategory = category;
        LoadWallpapers();
    }

    [RelayCommand]
    public void Search(string query)
    {
        SearchQuery = query;
        LoadWallpapers();
    }

    [RelayCommand]
    public void ToggleFavorite(WallpaperCardViewModel card)
    {
        var newFav = !card.IsFavorite;
        _repository.SetFavorite(card.Id, newFav);
        card.IsFavorite = newFav;

        if (SelectedCategory == "Favorites" && !newFav)
        {
            Wallpapers.Remove(card);
            TotalWallpapers = Wallpapers.Count;
            HasWallpapers = Wallpapers.Count > 0;
            IsEmpty = !HasWallpapers;
        }
    }

    [RelayCommand]
    public async Task DeleteWallpaperAsync(WallpaperCardViewModel card)
    {
        _libraryService.DeleteWallpaper(card.Id, deleteFromDisk: false);
        Wallpapers.Remove(card);
        TotalWallpapers = Wallpapers.Count;
        HasWallpapers = Wallpapers.Count > 0;
        IsEmpty = !HasWallpapers;
        StatusMessage = $"Removed \"{card.Title}\" from library.";
        await Task.CompletedTask;
    }

    [RelayCommand]
    public async Task ApplyWallpaperAsync(WallpaperCardViewModel card)
    {
        if (IsApplying) return;
        var cid = ApplyTrace.NewCorrelationId();
        ApplyTrace.Log("UI", "ApplyClicked", $"Title: {card.Title}", cid);
        ApplyTrace.Log("UI", "BusyFlagSet", null, cid);
        IsApplying = true;
        StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Informational;
        StatusMessage = $"Applying \"{card.Title}\"...";

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            ApplyTrace.Log("UI", "ApplyCommandStarted", $"Title: {card.Title}", cid);
            var res = await _wallpaperApplier.ApplyAsync(card.Id, null, cts.Token);
            if (res.IsSuccess)
            {
                StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Success;
                StatusMessage = $"\"{card.Title}\" applied to desktop.";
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
            Serilog.Log.Error("ApplyWallpaperAsync timed out after 20s for '{Title}'", card.Title);
        }
        catch (Exception ex)
        {
            StatusSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error;
            StatusMessage = $"Could not apply video: stage EXCEPTION (code 0x{ex.HResult:X8}) - {ex.Message}";
            ApplyTrace.Log("UI", "ApplyCommandFinished", $"FAIL: {ex.Message}", cid);
            Serilog.Log.Error(ex, "Unexpected exception in ApplyWallpaperAsync: {Title}", card.Title);
        }
        finally
        {
            IsApplying = false;
            ApplyTrace.Log("UI", "BusyFlagReleased", null, cid);
        }
    }

    public async Task ImportPathsAsync(IEnumerable<string> paths)
    {
        try
        {
            IsLoading = true;
            StatusMessage = "Importing files...";

            var imported = await _libraryService.BulkImportAsync(paths);
            LoadWallpapers();

            StatusMessage = $"Imported {imported.Count} items into library.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Import failed: {ex.Message}";
            Serilog.Log.Error(ex, "Unexpected exception during BulkImportAsync");
        }
        finally
        {
            IsLoading = false;
        }
    }
}
