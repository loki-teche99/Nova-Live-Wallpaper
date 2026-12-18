// Nova.App – Main window code-behind
// Blueprint: Section 17.2 – NavigationView, Mica

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Nova.App.Services;
using Nova.App.Views;

namespace Nova.App;

/// <summary>
/// Main application window. Hosts the shell NavigationView.
/// Blueprint: ADR-1 – App window can be closed while wallpapers keep playing.
/// </summary>
public sealed partial class MainWindow : Window
{
    private readonly INavigationService _navigationService;
    private readonly IWallpaperApplier _wallpaperApplier;

    public MainWindow(INavigationService navigationService, IWallpaperApplier wallpaperApplier)
    {
        Serilog.Log.Information("MainWindow constructor entered");
        _navigationService = navigationService;
        _wallpaperApplier = wallpaperApplier;
        this.InitializeComponent();

        Serilog.Log.Information("MainWindow InitializeComponent finished");

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        // Set minimum window size
        AppWindow.SetPresenter(Microsoft.UI.Windowing.AppWindowPresenterKind.Overlapped);
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1200, 800));

        // Navigate to the shell page which contains NavigationView
        Serilog.Log.Information("Navigating RootFrame to ShellPage");
        RootFrame.Navigate(typeof(ShellPage), null);

        // Warm up background Agent supervisor asynchronously
        _ = Task.Run(async () =>
        {
            try
            {
                Serilog.Log.Information("Starting background agent supervisor warmup on app startup...");
                var warmRes = await _wallpaperApplier.EnsureAgentRunningAsync();
                if (warmRes.IsSuccess)
                {
                    Serilog.Log.Information("Background agent supervisor warmup succeeded.");
                }
                else
                {
                    Serilog.Log.Warning("Background agent supervisor warmup returned failure: {Error}", warmRes.Error);
                }
            }
            catch (Exception ex)
            {
                Serilog.Log.Warning(ex, "Background agent warmup caught exception: {Message}", ex.Message);
            }
        });

        Serilog.Log.Information("MainWindow constructor finished");
    }

    private void RootFrame_NavigationFailed(object sender, NavigationFailedEventArgs e)
    {
        Serilog.Log.Fatal(e.Exception, "[MainWindow] RootFrame navigation failed to page {Page}: {Message}", 
            e.SourcePageType?.FullName, e.Exception?.Message);
        e.Handled = true;
    }
}
