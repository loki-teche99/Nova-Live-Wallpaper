// Nova.App – Shell page code-behind
// Blueprint: Section 17.2 – NavigationView
// Blueprint: Section 18 – UI/UX Acceptance Criteria – navigation works

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Nova.App.Services;
using Nova.App.ViewModels;

namespace Nova.App.Views;

/// <summary>
/// Shell page hosting the NavigationView.
/// Every visible navigation item has a real target page.
/// Blueprint: Section 18 – Every visible button has a valid action.
/// </summary>
public sealed partial class ShellPage : Page
{
    public static ShellPage? Current { get; private set; }
    public ShellViewModel ViewModel { get; }

    public bool CanGoBack => ContentFrame.CanGoBack;
    public void GoBack() => ContentFrame.GoBack();

    // Maps navigation tag strings to page types
    private static readonly Dictionary<string, Type> _pageMap = new()
    {
        ["Home"]        = typeof(HomePage),
        ["Online"]      = typeof(OnlinePage),
        ["Downloads"]   = typeof(DownloadsPage),
        ["Library"]     = typeof(LibraryPage),
        ["Favorites"]   = typeof(FavoritesPage),
        ["Studio"]      = typeof(StudioPage),
        ["Performance"] = typeof(PerformancePage),
        ["Settings"]    = typeof(SettingsPage),
    };

    public ShellPage()
    {
        Current = this;
        ViewModel = App.Services.GetRequiredService<ShellViewModel>();
        this.InitializeComponent();
    }

    private void NavView_Loaded(object sender, RoutedEventArgs e)
    {
        // Select Home by default
        NavView.SelectedItem = HomeNavItem;
        Navigate("Home");
    }

    private void NavView_SelectionChanged(NavigationView sender,
                                          NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is NavigationViewItem item &&
            item.Tag is string tag)
        {
            Navigate(tag);
        }
    }

    public void Navigate(string tag, object? parameter = null)
    {
        if (!_pageMap.TryGetValue(tag, out var pageType)) return;

        // Sync selected navigation item
        foreach (var item in NavView.MenuItems)
        {
            if (item is NavigationViewItem nvi && nvi.Tag?.ToString() == tag)
            {
                NavView.SelectedItem = nvi;
                break;
            }
        }
        foreach (var item in NavView.FooterMenuItems)
        {
            if (item is NavigationViewItem nvi && nvi.Tag?.ToString() == tag)
            {
                NavView.SelectedItem = nvi;
                break;
            }
        }

        if (ContentFrame.CurrentSourcePageType == pageType && parameter == null) return;

        try
        {
            ContentFrame.Navigate(pageType, parameter,
                new Microsoft.UI.Xaml.Media.Animation.EntranceNavigationTransitionInfo());
        }
        catch (Exception ex)
        {
            Serilog.Log.Fatal(ex, "ContentFrame.Navigate failed for page {Page} ({Tag}): {Message}", pageType.FullName, tag, ex.Message);
        }
    }

    private void ContentFrame_NavigationFailed(object sender, NavigationFailedEventArgs e)
    {
        Serilog.Log.Fatal(e.Exception, "[ShellPage] Navigation failed to {Page}: {Message}. HResult: 0x{HResult:X8}",
            e.SourcePageType?.FullName, e.Exception?.Message, e.Exception?.HResult ?? 0);
        e.Handled = true;
    }
}
