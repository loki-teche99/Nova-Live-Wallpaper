// Nova.Core – Application settings infrastructure
// Blueprint: Section 13.3 (user_preferences table), Section 17 (settings persist correctly)

namespace Nova.Core.Settings;

/// <summary>
/// Root application settings record.
/// Serialized to the user_preferences SQLite table.
/// Each property has a sensible default.
/// </summary>
public sealed class AppSettings
{
    // --- Appearance ---
    public string Theme { get; set; } = "Dark"; // "Dark" | "Light" | "System"
    public string AccentSource { get; set; } = "System"; // "System" | "NOVA"
    public double AnimationIntensity { get; set; } = 1.0; // 0 = off, 1 = full

    // --- Library ---
    public string LibraryRootPath { get; set; } = string.Empty; // Set during onboarding
    public bool LibrarySetupComplete { get; set; } = false;

    // --- Startup ---
    public bool StartWithWindows { get; set; } = false;
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public bool RestorePreviousWallpaperOnExit { get; set; } = true;

    // --- Wallpaper defaults ---
    public string DefaultFitMode { get; set; } = "Fill"; // "Fill"|"Fit"|"Stretch"|"Center"|"Span"
    public string AutoPauseMode { get; set; } = "WhenAppActive"; // "WhenAppActive" | "WhenMaximizedOrFullscreen" | "Never"
    public bool PauseOnFullscreen { get; set; } = true;
    public bool PauseOnBatteryBelow { get; set; } = true;
    public int PauseWhenBatteryPct { get; set; } = 15;
    public int EcoWhenBatteryPct { get; set; } = 25;
    public int ReduceWhenBatteryPct { get; set; } = 50;

    // --- Downloads ---
    public long DownloadPromptAboveBytes { get; set; } = 1_073_741_824L;  // 1 GB
    public long DownloadHardCapBytes { get; set; } = 4_294_967_296L;       // 4 GB
    public bool WatchedFolderEnabled { get; set; } = false;
    public string WatchedFolderPath { get; set; } = string.Empty;
    public bool WatchedFolderMove { get; set; } = true; // true = move, false = copy

    // --- Browser ---
    public bool BrowserHistoryEnabled { get; set; } = true;
    public bool OpenExternalFallback { get; set; } = true;

    // --- Audio ---
    public bool WallpaperAudioEnabled { get; set; } = false; // opt-in per blueprint

    // --- Notifications ---
    public bool DownloadToastEnabled { get; set; } = true;

    // --- Privacy ---
    public bool DiagnosticBundleIncludeHistory { get; set; } = false;

    // --- Onboarding ---
    public bool OnboardingComplete { get; set; } = false;
    public string PowerPreference { get; set; } = "Balanced"; // chosen during onboarding
}

/// <summary>
/// Service contract for persisting and loading application settings.
/// Implementation uses the user_preferences SQLite table.
/// </summary>
public interface ISettingsService
{
    /// <summary>Loads current settings. Returns defaults if no settings exist yet.</summary>
    Task<AppSettings> LoadAsync(CancellationToken ct = default);

    /// <summary>Persists all settings atomically.</summary>
    Task SaveAsync(AppSettings settings, CancellationToken ct = default);

    /// <summary>Loads a single typed setting value by key.</summary>
    Task<T?> GetAsync<T>(string key, T? defaultValue = default, CancellationToken ct = default);

    /// <summary>Persists a single typed setting value.</summary>
    Task SetAsync<T>(string key, T value, CancellationToken ct = default);
}
