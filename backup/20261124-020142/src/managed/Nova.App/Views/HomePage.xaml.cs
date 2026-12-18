// Nova.App – Home page code-behind
// Blueprint: Section 17.3 (screen 3), Section 6.5 – Wallpaper apply

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Nova.App.ViewModels;

namespace Nova.App.Views;

public sealed partial class HomePage : Page
{
    public HomeViewModel ViewModel { get; }

    public HomePage()
    {
        ViewModel = App.Services.GetRequiredService<HomeViewModel>();
        this.InitializeComponent();
    }

    // ── Converter helpers for XAML x:Bind ──────────────────────────────

    public Visibility ConvertToVisibility(bool value) =>
        value ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ConvertToInvertedVisibility(bool value) =>
        value ? Visibility.Collapsed : Visibility.Visible;

    public bool HasStatusMessage(string? msg) =>
        !string.IsNullOrWhiteSpace(msg);

    // ── Wallpaper action handlers ──────────────────────────────────────

    private void ApplyHeroWallpaper_Click(object sender, RoutedEventArgs e)
    {
        var target = ViewModel.AppliedWallpaper ?? ViewModel.SelectedPreviewWallpaper;
        if (target != null)
        {
            ViewModel.ApplyWallpaper(target);
        }
    }

    private void StopWallpaper_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.StopWallpaper();
    }

    private void CardApply_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: WallpaperCardViewModel card })
        {
            ViewModel.ApplyWallpaper(card);
        }
    }

    private void CardFavorite_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: WallpaperCardViewModel card })
        {
            ViewModel.ToggleFavorite(card);
        }
    }

    // ── Navigation helpers (open sibling pages via the shell) ──────────

    private void BrowseLibrary_Click(object sender, RoutedEventArgs e) =>
        NavigateInShell("Library");

    private void OpenBrowser_Click(object sender, RoutedEventArgs e) =>
        NavigateInShell("Online");

    private void SeeAllLibrary_Click(object sender, RoutedEventArgs e) =>
        NavigateInShell("Library");

    // ── Website tile handlers (open inside NOVA's built-in WebView2) ──

    private void OpenPexels_Click(object sender, RoutedEventArgs e) =>
        OpenWebsite("https://www.pexels.com");

    private void OpenPixabay_Click(object sender, RoutedEventArgs e) =>
        OpenWebsite("https://pixabay.com");

    private void OpenWikimedia_Click(object sender, RoutedEventArgs e) =>
        OpenWebsite("https://commons.wikimedia.org");

    private void OpenOpenverse_Click(object sender, RoutedEventArgs e) =>
        OpenWebsite("https://openverse.org");

    private void OpenPolyHaven_Click(object sender, RoutedEventArgs e) =>
        OpenWebsite("https://polyhaven.com");

    private void AddWebsite_Click(object sender, RoutedEventArgs e) =>
        NavigateInShell("Online");

    // ── Private helpers ────────────────────────────────────────────────

    private void NavigateInShell(string tag)
    {
        ShellPage.Current?.Navigate(tag);
    }

    private static void OpenWebsite(string url)
    {
        ShellPage.Current?.Navigate("Online", url);
    }
}
