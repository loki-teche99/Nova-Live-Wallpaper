// Nova.App – Favorites Page Code-Behind
// Displays starred wallpapers and provides instant apply and library navigation

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Nova.App.Services;
using Nova.App.ViewModels;
using Nova.Library.Database;

namespace Nova.App.Views;

public sealed partial class FavoritesPage : Page, INotifyPropertyChanged
{
    private readonly WallpaperRepository _repository;
    private readonly IWallpaperApplier _wallpaperApplier;

    public ObservableCollection<WallpaperCardViewModel> FavoriteWallpapers { get; } = new();

    private bool _hasFavorites;
    public bool HasFavorites
    {
        get => _hasFavorites;
        set { _hasFavorites = value; OnPropertyChanged(); }
    }

    private string _statusMessage = string.Empty;
    public string StatusMessage
    {
        get => _statusMessage;
        set { _statusMessage = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public FavoritesPage()
    {
        _repository = App.Services.GetRequiredService<WallpaperRepository>();
        _wallpaperApplier = App.Services.GetRequiredService<IWallpaperApplier>();
        this.InitializeComponent();
        this.Loaded += (s, e) => LoadFavorites();
    }

    public Visibility ConvertToVisibility(bool val) => val ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ConvertToInvertedVisibility(bool val) => val ? Visibility.Collapsed : Visibility.Visible;
    public bool HasStatus(string? msg) => !string.IsNullOrWhiteSpace(msg);

    public void LoadFavorites()
    {
        FavoriteWallpapers.Clear();
        var favs = _repository.GetAll(favoritesOnly: true);
        foreach (var f in favs)
        {
            FavoriteWallpapers.Add(WallpaperCardViewModel.FromModel(f));
        }
        HasFavorites = FavoriteWallpapers.Count > 0;
    }

    private void GoToLibrary_Click(object sender, RoutedEventArgs e)
    {
        ShellPage.Current?.Navigate("Library");
    }

    private async void CardApply_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: WallpaperCardViewModel card })
        {
            StatusMessage = $"Applying '{card.Title}'...";
            var res = await _wallpaperApplier.ApplyAsync(card.Id);
            StatusMessage = res.IsSuccess
                ? $"Applied '{card.Title}' to desktop."
                : $"Failed to apply: {res.Error}";
        }
    }
}
