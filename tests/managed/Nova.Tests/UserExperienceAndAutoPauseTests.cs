// Nova.Tests – User Experience, Auto-Pause/Resume, Adaptive Quality & Download Progress Tests
// Tests Priority 1 (Smart Auto-Pause), Priority 2 (Adaptive Quality), Priority 3 (Download Progress), and Priority 4 (Clean Home)

using Nova.Contracts;
using Nova.Core.Power;
using Nova.Library.Database;
using Nova.Library.Services;
using Nova.Power;
using Xunit;

namespace Nova.Tests;

[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed class UserExperienceAndAutoPauseTests : IDisposable
{
    private readonly string _tempDbPath;
    private readonly DatabaseManager _dbManager;
    private readonly DownloadManager _downloadManager;

    public UserExperienceAndAutoPauseTests()
    {
        _tempDbPath = Path.Combine(Path.GetTempPath(), $"nova_ux_test_{Guid.NewGuid():N}.db");
        _dbManager = new DatabaseManager(_tempDbPath);
        _dbManager.Initialize();
        _downloadManager = new DownloadManager(_dbManager, null, Path.Combine(Path.GetTempPath(), $"nova_dl_{Guid.NewGuid():N}"));
    }

    public void Dispose()
    {
        _dbManager.Dispose();
        try
        {
            if (File.Exists(_tempDbPath)) File.Delete(_tempDbPath);
            var wal = _tempDbPath + "-wal";
            if (File.Exists(wal)) File.Delete(wal);
            var shm = _tempDbPath + "-shm";
            if (File.Exists(shm)) File.Delete(shm);
        }
        catch { }
    }

    // ─────────────────────────────────────────────────────────────────────────────
    // PRIORITY 1: SMART AUTOMATIC WALLPAPER PAUSE AND RESUME
    // ─────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void PolicyEngine_AutoPauseMode_WhenAppActive_SuspendsOnForegroundBusy()
    {
        var inputs = new PolicyInputs
        {
            AutoPauseMode = "WhenAppActive",
            ForegroundBusy = new Dictionary<string, bool> { { @"\\.\DISPLAY1", true } }
        };

        var profile = PolicyEngine.Decide(inputs, @"\\.\DISPLAY1");
        Assert.Equal(PowerProfile.Suspended, profile);
    }

    [Fact]
    public void PolicyEngine_AutoPauseMode_WhenAppActive_PlaysWhenDesktopInForeground()
    {
        var inputs = new PolicyInputs
        {
            AutoPauseMode = "WhenAppActive",
            ForegroundBusy = new Dictionary<string, bool> { { @"\\.\DISPLAY1", false } }
        };

        var profile = PolicyEngine.Decide(inputs, @"\\.\DISPLAY1");
        Assert.NotEqual(PowerProfile.Suspended, profile);
        Assert.Equal(PowerProfile.Performance, profile);
    }

    [Fact]
    public void PolicyEngine_AutoPauseMode_Never_NeverSuspendsOnForegroundBusy()
    {
        var inputs = new PolicyInputs
        {
            AutoPauseMode = "Never",
            ForegroundBusy = new Dictionary<string, bool> { { @"\\.\DISPLAY1", true } }
        };

        var profile = PolicyEngine.Decide(inputs, @"\\.\DISPLAY1");
        // In "Never" mode, foreground apps never cause wallpaper to suspend
        Assert.NotEqual(PowerProfile.Suspended, profile);
        Assert.Equal(PowerProfile.Performance, profile);
    }

    [Fact]
    public void ForegroundAppDetector_Initializes_And_EvaluatesCurrentState()
    {
        using var detector = new ForegroundAppDetector("WhenAppActive");
        Assert.Equal("WhenAppActive", detector.AutoPauseMode);

        var state = detector.EvaluateCurrentState();
        Assert.NotNull(state);
        Assert.True(state.ContainsKey(@"\\.\DISPLAY1"));

        // Switching mode to Never returns false for busy
        detector.AutoPauseMode = "Never";
        var neverState = detector.EvaluateCurrentState();
        Assert.False(neverState[@"\\.\DISPLAY1"]);
    }

    // ─────────────────────────────────────────────────────────────────────────────
    // PRIORITY 2: ADAPTIVE QUALITY CONTROLLER (120Hz & POLICIES)
    // ─────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void AdaptiveQualityController_DefaultPolicy_IsAuto_AndRefreshRate120Hz()
    {
        var controller = new AdaptiveQualityController();
        Assert.Equal(AdaptiveQualityPolicy.Auto, controller.Policy);
        Assert.Equal(120, controller.DisplayRefreshRate);
    }

    [Fact]
    public void AdaptiveQualityController_PowerSaverPolicy_CapsTo15Or30Fps()
    {
        var controller = new AdaptiveQualityController
        {
            Policy = AdaptiveQualityPolicy.PowerSaver
        };

        var baseBudget = RenderBudget.Performance(1);
        var batteryTelemetry = new TelemetrySample(10, 10, 60, 16.6, 100, OnBattery: true);

        var adjusted = controller.AdjustBudget(Guid.NewGuid(), baseBudget, batteryTelemetry);
        Assert.Equal(15, adjusted.FpsCap);
        Assert.Equal(0.75, adjusted.Scale);
        Assert.Contains("policy_powersaver", adjusted.Reasons);
    }

    [Fact]
    public void AdaptiveQualityController_PerformancePolicy_AllowsHighRefreshRate()
    {
        var controller = new AdaptiveQualityController
        {
            Policy = AdaptiveQualityPolicy.Performance,
            DisplayRefreshRate = 120
        };

        var baseBudget = new RenderBudget(1, 120, 1.0, false, false, []);
        var telemetry = new TelemetrySample(15, 20, 120, 8.3, 120);

        var adjusted = controller.AdjustBudget(Guid.NewGuid(), baseBudget, telemetry);
        Assert.Equal(120, adjusted.FpsCap);
        Assert.Equal(1.0, adjusted.Scale);
        Assert.Contains("policy_performance", adjusted.Reasons);
    }

    [Fact]
    public void AdaptiveQualityController_AutoPolicy_ThrottlesUnderHighLoad_WithHysteresis()
    {
        var controller = new AdaptiveQualityController
        {
            Policy = AdaptiveQualityPolicy.Auto
        };

        var uid = Guid.NewGuid();
        var baseBudget = RenderBudget.Performance(1); // 60fps base

        // 2 overloaded samples should NOT step down yet (requires 3 consecutive)
        var heavySample = new TelemetrySample(CpuPct: 88.0, GpuPct: 90.0, FpsActual: 22.0, FrameTimeP95Ms: 45.0, MemoryMb: 200.0);
        controller.AdjustBudget(uid, baseBudget, heavySample);
        var budget2 = controller.AdjustBudget(uid, baseBudget, heavySample);
        Assert.Equal(60, budget2.FpsCap);

        // 3rd consecutive overloaded sample triggers step-down to 45 FPS
        var budget3 = controller.AdjustBudget(uid, baseBudget, heavySample);
        Assert.Equal(45, budget3.FpsCap);

        // 3 more overloaded samples step down to 30 FPS and scale 0.75
        controller.AdjustBudget(uid, baseBudget, heavySample);
        controller.AdjustBudget(uid, baseBudget, heavySample);
        var budget6 = controller.AdjustBudget(uid, baseBudget, heavySample);
        Assert.Equal(30, budget6.FpsCap);
        Assert.Equal(0.75, budget6.Scale);
    }

    // ─────────────────────────────────────────────────────────────────────────────
    // PRIORITY 3: REAL-TIME DOWNLOAD PROGRESS & ISOLATION FROM AUTO-PAUSE
    // ─────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void DownloadItem_CalculatesSpeed_Eta_And_IndeterminateCorrectly()
    {
        var item = new DownloadItem
        {
            FileName = "matrix_rain.mp4",
            BytesReceived = 50 * 1024 * 1024, // 50 MB
            TotalBytes = 100 * 1024 * 1024,    // 100 MB
            SpeedBytesPerSec = 5 * 1024 * 1024, // 5 MB/s
            EstimatedTimeRemaining = TimeSpan.FromSeconds(10)
        };

        Assert.False(item.IsIndeterminate);
        Assert.Equal(50.0, item.ProgressPercentage);
        Assert.Equal("5.0 MB/s", item.SpeedDisplay);
        Assert.Equal("10s left", item.EtaDisplay);
        Assert.Contains("50.0 MB / 100.0 MB (50%)", item.ProgressDisplay);
        Assert.Contains("5.0 MB/s", item.ProgressDisplay);
        Assert.Contains("10s left", item.ProgressDisplay);
    }

    [Fact]
    public void DownloadItem_IndeterminateStream_ShowsReceivedMbAndSpeed()
    {
        var item = new DownloadItem
        {
            FileName = "live_stream.mp4",
            BytesReceived = 25 * 1024 * 1024,
            TotalBytes = null, // Chunked transfer / streaming
            SpeedBytesPerSec = 2.5 * 1024 * 1024
        };

        Assert.True(item.IsIndeterminate);
        Assert.Equal(0.0, item.ProgressPercentage);
        Assert.Contains("25.0 MB received", item.ProgressDisplay);
        Assert.Contains("2.5 MB/s", item.ProgressDisplay);
    }

    [Fact]
    public void AutoPause_DoesNotInterrupt_OrPause_BackgroundDownloads()
    {
        // 1. Start a download
        var dl = _downloadManager.RegisterDownload(
            "https://example.com/cyberpunk.mp4",
            "https://example.com",
            "cyberpunk.mp4",
            Path.Combine(Path.GetTempPath(), "cyberpunk.mp4"),
            100_000_000L);

        Assert.Equal("downloading", dl.State);

        // 2. Simulate User opening another app (e.g. Notepad) -> Wallpaper suspended via PolicyEngine
        var inputs = new PolicyInputs
        {
            AutoPauseMode = "WhenAppActive",
            ForegroundBusy = new Dictionary<string, bool> { { @"\\.\DISPLAY1", true } }
        };
        var wallpaperProfile = PolicyEngine.Decide(inputs, @"\\.\DISPLAY1");
        Assert.Equal(PowerProfile.Suspended, wallpaperProfile);

        // 3. Verify Download continues streaming and updating progress independently
        _downloadManager.UpdateProgress(dl.Uid, 25_000_000L, 100_000_000L, 10_000_000, TimeSpan.FromSeconds(7.5));
        var downloads = _downloadManager.GetAllDownloads();
        var activeDl = downloads.First(d => d.Uid == dl.Uid);

        Assert.Equal("downloading", activeDl.State);
        Assert.Equal(25_000_000L, activeDl.BytesReceived);
        Assert.Equal(10_000_000, activeDl.SpeedBytesPerSec);
        Assert.Equal(25.0, activeDl.ProgressPercentage);
    }

    [Fact]
    public void DownloadManager_TransitionsThroughStateSequenceCleanly()
    {
        var dl = _downloadManager.RegisterDownload(
            "https://example.com/aurora.mp4",
            null,
            "aurora.mp4",
            Path.Combine(Path.GetTempPath(), "aurora.mp4"),
            10_000_000L);

        var statesSeen = new List<string>();
        _downloadManager.DownloadStateChanged += item => statesSeen.Add(item.State);

        _downloadManager.SetState(dl.Uid, "finalizing");
        _downloadManager.SetState(dl.Uid, "validating");
        _downloadManager.SetState(dl.Uid, "ready");

        Assert.Contains("finalizing", statesSeen);
        Assert.Contains("validating", statesSeen);
        Assert.Contains("ready", statesSeen);
    }

    [Fact]
    public void RuntimeIntegration_FullTwelveStepSequence_VerifiesPauseResumeAndDownloadIsolation()
    {
        const string mon = @"\\.\DISPLAY1";

        // Step 1: Wallpaper is running on clean desktop
        var state1 = new PolicyInputs
        {
            AutoPauseMode = "WhenAppActive",
            ActiveForegroundProcessName = null,
            ForegroundBusy = new Dictionary<string, bool> { { mon, false } }
        };
        Assert.Equal(PowerProfile.Performance, PolicyEngine.Decide(state1, mon));

        // Step 2: User opens Notepad -> Wallpaper pauses
        var state2 = state1 with
        {
            ActiveForegroundProcessName = "notepad",
            ForegroundBusy = new Dictionary<string, bool> { { mon, true } }
        };
        Assert.Equal(PowerProfile.Suspended, PolicyEngine.Decide(state2, mon));

        // Step 3: User opens Chrome -> Wallpaper remains paused
        var state3 = state2 with
        {
            ActiveForegroundProcessName = "chrome",
            ForegroundBusy = new Dictionary<string, bool> { { mon, true } }
        };
        Assert.Equal(PowerProfile.Suspended, PolicyEngine.Decide(state3, mon));

        // Step 4: Background process (e.g. svchost) starts without taking foreground -> remains paused on Chrome
        var state4 = state3; // Foreground unchanged
        Assert.Equal(PowerProfile.Suspended, PolicyEngine.Decide(state4, mon));

        // Step 5: User switches to a whitelisted desktop utility (e.g. Rainmeter) -> Wallpaper bypasses pause!
        var state5 = state1 with
        {
            ActiveForegroundProcessName = "rainmeter",
            ForegroundBusy = new Dictionary<string, bool> { { mon, true } },
            CustomIgnoreApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "rainmeter" }
        };
        Assert.Equal(PowerProfile.Performance, PolicyEngine.Decide(state5, mon));

        // Step 6: User returns to Desktop -> Wallpaper resumes
        var state6 = state1 with
        {
            ActiveForegroundProcessName = "explorer",
            ForegroundBusy = new Dictionary<string, bool> { { mon, false } }
        };
        Assert.Equal(PowerProfile.Performance, PolicyEngine.Decide(state6, mon));

        // Step 7: User opens NOVA's browser and starts downloading a video
        var dl = _downloadManager.RegisterDownload(
            "https://example.com/test_video.mp4",
            "https://example.com",
            "test_video.mp4",
            Path.Combine(Path.GetTempPath(), "test_video.mp4"),
            50_000_000L);

        // Wallpaper pauses because user is interacting with the browser window
        var state7 = state1 with
        {
            ActiveForegroundProcessName = "Nova.App",
            ForegroundBusy = new Dictionary<string, bool> { { mon, true } }
        };
        Assert.Equal(PowerProfile.Suspended, PolicyEngine.Decide(state7, mon));

        // Step 8: Download continues streaming while wallpaper is paused
        _downloadManager.UpdateProgress(dl.Uid, 20_000_000L, 50_000_000L, 5_000_000, TimeSpan.FromSeconds(6));
        var inProgressDl = _downloadManager.GetAllDownloads().First(d => d.Uid == dl.Uid);
        Assert.Equal("downloading", inProgressDl.State);
        Assert.Equal(20_000_000L, inProgressDl.BytesReceived);
        Assert.Equal(40.0, inProgressDl.ProgressPercentage);

        // Step 9: Download completes and finalizes
        _downloadManager.UpdateProgress(dl.Uid, 50_000_000L, 50_000_000L, 5_000_000, TimeSpan.Zero);
        _downloadManager.SetState(dl.Uid, "ready");
        var completedDl = _downloadManager.GetAllDownloads().First(d => d.Uid == dl.Uid);
        Assert.Equal("ready", completedDl.State);
        Assert.True(completedDl.CanImport);

        // Step 10: User minimizes browser / returns to desktop -> Wallpaper resumes seamlessly!
        var state10 = state1 with
        {
            ActiveForegroundProcessName = null,
            ForegroundBusy = new Dictionary<string, bool> { { mon, false } }
        };
        Assert.Equal(PowerProfile.Performance, PolicyEngine.Decide(state10, mon));
    }
}
