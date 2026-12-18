// Nova.App – Library Page Code-Behind
// Blueprint: Section 13 – Local library, Section 17 – UI layout

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Nova.App.ViewModels;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Nova.App.Views;

public sealed partial class LibraryPage : Page
{
    public LibraryViewModel ViewModel { get; }

    public LibraryPage()
    {
        ViewModel = App.Services.GetRequiredService<LibraryViewModel>();
        this.InitializeComponent();
        this.Loaded += (s, e) => ViewModel.LoadWallpapers();
    }

    public Visibility ConvertToVisibility(bool value) =>
        value ? Visibility.Visible : Visibility.Collapsed;

    public string GetHeartGlyph(bool isFav) =>
        isFav ? "\uEB52" : "\uEB51";

    public bool HasStatus(string? msg) =>
        !string.IsNullOrWhiteSpace(msg);

    public string FormatTotal(int total) =>
        $"{total} wallpaper{(total == 1 ? "" : "s")} in collection";

    private async void ImportButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FileOpenPicker();
            picker.ViewMode = PickerViewMode.Thumbnail;
            picker.SuggestedStartLocation = PickerLocationId.PicturesLibrary;
            picker.FileTypeFilter.Add(".mp4");
            picker.FileTypeFilter.Add(".png");
            picker.FileTypeFilter.Add(".jpg");
            picker.FileTypeFilter.Add(".jpeg");
            picker.FileTypeFilter.Add(".gif");
            picker.FileTypeFilter.Add(".webp");
            picker.FileTypeFilter.Add(".bmp");
            picker.FileTypeFilter.Add(".glb");
            picker.FileTypeFilter.Add(".nova");

            var hwnd = WindowNative.GetWindowHandle(App.MainWindow);
            InitializeWithWindow.Initialize(picker, hwnd);

            var files = await picker.PickMultipleFilesAsync();
            if (files != null && files.Count > 0)
            {
                var paths = files.Select(f => f.Path).ToList();
                await ViewModel.ImportPathsAsync(paths);
            }
        }
        catch (Exception ex)
        {
            ViewModel.StatusMessage = $"Import canceled or failed: {ex.Message}";
        }
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.LoadWallpapers();
    }

    private void SearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
        {
            ViewModel.Search(sender.Text);
        }
    }

    private void SearchBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        ViewModel.Search(args.QueryText);
    }

    private void CategoryPivot_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CategoryPivot.SelectedItem is PivotItem item && item.Tag is string cat)
        {
            ViewModel.SelectCategory(cat);
        }
    }

    private void FavoriteButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: WallpaperCardViewModel card })
        {
            ViewModel.ToggleFavorite(card);
        }
    }

    private void CardApply_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: WallpaperCardViewModel card })
        {
            _ = ViewModel.ApplyWallpaperAsync(card);
        }
    }

    private void CardMenu_Click(object sender, RoutedEventArgs e)
    {
        // Flyout is opened automatically via Button.Flyout
    }

    private void MenuApply_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: WallpaperCardViewModel card })
        {
            _ = ViewModel.ApplyWallpaperAsync(card);
        }
    }

    private void MenuFavorite_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: WallpaperCardViewModel card })
        {
            ViewModel.ToggleFavorite(card);
        }
    }

    private async void MenuDelete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: WallpaperCardViewModel card })
        {
            await ViewModel.DeleteWallpaperAsync(card);
        }
    }
}
