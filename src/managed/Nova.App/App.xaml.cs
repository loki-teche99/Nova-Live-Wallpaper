// Nova.App – Application entry point and dependency injection host
// Blueprint: Section 5 – Process architecture

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Nova.App.Services;
using Nova.App.ViewModels;
using Nova.Contracts;
using Nova.Core.Desktop;
using Nova.Core.Settings;
using Nova.Library.Database;
using Nova.Library.Services;
using Nova.Library.Settings;
using Serilog;
using System.IO;

namespace Nova.App;

/// <summary>
/// NOVA Live WinUI application entry point.
/// Sets up DI container and launches the main window.
/// Blueprint: ADR-1 – App starts on demand; closes without killing wallpapers.
/// </summary>
public sealed partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;
    public static MainWindow? MainWindow { get; private set; }

    public App()
    {
        this.InitializeComponent();
        ConfigureLogging();

        this.UnhandledException += (s, e) =>
        {
            Log.Fatal(e.Exception, "Unhandled application exception in XAML pipeline: {Message}. HResult: 0x{HResult:X8}. Stack: {StackTrace}", 
                e.Message, e.Exception?.HResult ?? 0, e.Exception?.StackTrace);
            if (e.Message?.Contains("Cannot find a Resource with the Name/Key", StringComparison.OrdinalIgnoreCase) == true)
            {
                Log.Error("CRITICAL XAML RESOURCE RESOLUTION FAILURE: {Detail}", e.Message);
            }
            e.Handled = true;
        };

        AppDomain.CurrentDomain.UnhandledException += (s, e) =>
        {
            if (e.ExceptionObject is Exception ex)
            {
                Log.Fatal(ex, "AppDomain unhandled exception: {Message}. HResult: 0x{HResult:X8}", ex.Message, ex.HResult);
            }
        };

        TaskScheduler.UnobservedTaskException += (s, e) =>
        {
            Log.Error(e.Exception, "Unobserved task exception: {Message}", e.Exception.Message);
            e.SetObserved();
        };

        Services = ConfigureServices();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Log.Information("OnLaunched entered");
        // Initialize SQLite database
        try
        {
            var db = Services.GetRequiredService<DatabaseManager>();
            var initRes = db.Initialize();
            if (initRes.IsFailure)
            {
                Log.Error("Database init failed: {Error}", initRes.Error);
            }
            else
            {
                Log.Information("Database successfully initialized on launch");
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Unexpected error during database initialization");
        }

        try
        {
            Log.Information("Resolving MainWindow from DI container");
            MainWindow = Services.GetRequiredService<MainWindow>();
            Log.Information("Activating MainWindow");
            MainWindow.Activate();
            Log.Information("MainWindow activated successfully");
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Failed to resolve or activate MainWindow: {Message}", ex.Message);
            throw;
        }
    }

    private static void ConfigureLogging()
    {
        var logFolder = Nova.Core.Diagnostics.LogHelper.GetLogsDirectory();

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .WriteTo.File(
                Path.Combine(logFolder, "nova-app-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7,
                outputTemplate: "[{Timestamp:yyyy-MM-dd HH:mm:ss.fff} {Level:u3}] [PID:{ProcessId}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
            .Enrich.WithProperty("ProcessId", Environment.ProcessId)
            .CreateLogger();

        Log.Information("NOVA Live App starting. Version: {Version}, Directory: {Dir}",
            GetApplicationVersion(),
            AppContext.BaseDirectory);
    }

    public static string GetApplicationVersion()
    {
        try
        {
            var v = Windows.ApplicationModel.Package.Current.Id.Version;
            return $"{v.Major}.{v.Minor}.{v.Build}.{v.Revision}";
        }
        catch
        {
            return typeof(App).Assembly.GetName().Version?.ToString() ?? "1.0.0.2";
        }
    }

    private static IServiceProvider ConfigureServices()
    {
        var services = new ServiceCollection();

        // Logging
        services.AddLogging(logging =>
        {
            logging.ClearProviders();
            logging.AddSerilog(dispose: true);
        });

        // Database and Settings
        var dbPath = DatabaseManager.GetDefaultDatabasePath();
        services.AddSingleton(new DatabaseManager(dbPath));
        services.AddSingleton<ISettingsService, SqliteSettingsService>();
        services.AddSingleton<WallpaperRepository>();
        services.AddSingleton<IDesktopWallpaperService, DesktopWallpaperService>();
        services.AddSingleton<IAgentClient, AgentClient>();
        services.AddSingleton<IWallpaperApplier, WallpaperApplier>();
        services.AddSingleton<ILibraryService, LibraryService>();
        services.AddSingleton<IDownloadManager, DownloadManager>();
        services.AddSingleton<PlaylistService>();

        // Core services
        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<IThemeService, ThemeService>();

        // ViewModels (transient so each page gets a fresh instance)
        services.AddTransient<ShellViewModel>();
        services.AddTransient<HomeViewModel>();
        services.AddTransient<LibraryViewModel>();
        services.AddSingleton<DownloadsViewModel>();
        services.AddTransient<OnlineViewModel>();
        services.AddTransient<StudioViewModel>();
        services.AddTransient<PerformanceViewModel>();
        services.AddTransient<SettingsViewModel>();

        // Windows (singleton)
        services.AddSingleton<MainWindow>();

        return services.BuildServiceProvider();
    }
}
