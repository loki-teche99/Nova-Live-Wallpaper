// Nova.Tests – PolicyEngine Table Tests (T-30, T-33, T-34, T-35)
// Blueprint: Section 8.3 – Precedence table & tests

using Nova.Core.Power;
using Xunit;

namespace Nova.Tests;

public class PolicyEngineTests
{
    private const string Monitor1 = @"\\.\DISPLAY1";

    [Fact]
    public void AC_NormalLoad_ReturnsPerformance()
    {
        var inputs = new PolicyInputs
        {
            OnBattery = false,
            BatteryPct = 100,
            PauseOnFullscreen = true,
        };

        var profile = PolicyEngine.Decide(inputs, Monitor1);
        Assert.Equal(PowerProfile.Performance, profile);
    }

    [Fact]
    public void ChargerConnected_DoesNotOverrideFullscreenPause_T30()
    {
        // T-30: Connected charger must NEVER override a fullscreen pause
        var inputs = new PolicyInputs
        {
            OnBattery = false, // on AC charger
            BatteryPct = 100,
            PauseOnFullscreen = true,
            ForegroundBusy = new Dictionary<string, bool> { [Monitor1] = true }
        };

        var profile = PolicyEngine.Decide(inputs, Monitor1);
        Assert.Equal(PowerProfile.Suspended, profile);
    }

    [Fact]
    public void ChargerConnected_DoesNotOverrideLockPause_T30()
    {
        var inputs = new PolicyInputs
        {
            OnBattery = false, // on AC charger
            SessionLocked = true
        };

        var profile = PolicyEngine.Decide(inputs, Monitor1);
        Assert.Equal(PowerProfile.Suspended, profile);
    }

    [Fact]
    public void DisplayOff_ReturnsSuspended()
    {
        var inputs = new PolicyInputs
        {
            DisplayOff = true
        };

        var profile = PolicyEngine.Decide(inputs, Monitor1);
        Assert.Equal(PowerProfile.Suspended, profile);
    }

    [Fact]
    public void ManualPause_ReturnsSuspended()
    {
        var inputs = new PolicyInputs
        {
            ManualPause = true
        };

        var profile = PolicyEngine.Decide(inputs, Monitor1);
        Assert.Equal(PowerProfile.Suspended, profile);
    }

    [Theory]
    [InlineData(80, PowerProfile.Balanced)]       // Normal battery -> Balanced
    [InlineData(45, PowerProfile.BalancedLite)]   // < 50% -> BalancedLite
    [InlineData(20, PowerProfile.Eco)]            // < 25% -> Eco
    [InlineData(10, PowerProfile.Suspended)]      // < 15% -> Suspended
    public void BatteryThresholds_ApplyCorrectProfiles(int batteryPct, PowerProfile expected)
    {
        var inputs = new PolicyInputs
        {
            OnBattery = true,
            BatteryPct = batteryPct,
            PauseBelow = 15,
            EcoBelow = 25,
            ReduceBelow = 50
        };

        var profile = PolicyEngine.Decide(inputs, Monitor1);
        Assert.Equal(expected, profile);
    }

    [Fact]
    public void EnergySaver_CapsAtEco()
    {
        var inputs = new PolicyInputs
        {
            OnBattery = false, // even on AC
            EnergySaverActive = true
        };

        var profile = PolicyEngine.Decide(inputs, Monitor1);
        Assert.Equal(PowerProfile.Eco, profile);
    }

    [Fact]
    public void WallpaperCeiling_CapsMaxProfile()
    {
        var inputs = new PolicyInputs
        {
            OnBattery = false,
            WallpaperCeiling = PowerProfile.Eco
        };

        var profile = PolicyEngine.Decide(inputs, Monitor1);
        Assert.Equal(PowerProfile.Eco, profile);
    }

    [Fact]
    public void MonitorCeiling_CapsMaxProfile()
    {
        var inputs = new PolicyInputs
        {
            OnBattery = false,
            MonitorCeiling = PowerProfile.Balanced
        };

        var profile = PolicyEngine.Decide(inputs, Monitor1);
        Assert.Equal(PowerProfile.Balanced, profile);
    }

    [Fact]
    public void CustomPauseApp_ForcesSuspended_EvenWhenAutoPauseModeIsNever()
    {
        var inputs = new PolicyInputs
        {
            OnBattery = false,
            AutoPauseMode = "Never", // Global setting is Never
            ActiveForegroundProcessName = "cyberpunk2077",
            CustomPauseApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "cyberpunk2077", "blender" }
        };

        var profile = PolicyEngine.Decide(inputs, Monitor1);
        Assert.Equal(PowerProfile.Suspended, profile);
    }

    [Fact]
    public void CustomIgnoreApp_BypassesForegroundBusy_ReturnsPerformance()
    {
        var inputs = new PolicyInputs
        {
            OnBattery = false,
            AutoPauseMode = "WhenAppActive",
            ActiveForegroundProcessName = "rainmeter",
            ForegroundBusy = new Dictionary<string, bool> { [Monitor1] = true },
            CustomIgnoreApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "rainmeter", "discord_overlay" }
        };

        var profile = PolicyEngine.Decide(inputs, Monitor1);
        Assert.Equal(PowerProfile.Performance, profile);
    }

    [Fact]
    public void UnlistedApp_ObeysStandardForegroundBusyPolicy()
    {
        var inputs = new PolicyInputs
        {
            OnBattery = false,
            AutoPauseMode = "WhenAppActive",
            ActiveForegroundProcessName = "notepad",
            ForegroundBusy = new Dictionary<string, bool> { [Monitor1] = true },
            CustomIgnoreApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "rainmeter" },
            CustomPauseApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "cyberpunk2077" }
        };

        var profile = PolicyEngine.Decide(inputs, Monitor1);
        Assert.Equal(PowerProfile.Suspended, profile);
    }
}
