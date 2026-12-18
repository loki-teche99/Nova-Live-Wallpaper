// Nova.Tests – Power Policy Integration Tests
// Blueprint: Section 8 – Adaptive power engine, Section 9 – Fullscreen detection, T-30 to T-35

using Nova.Contracts;
using Nova.Core.Power;
using Nova.Power;
using Xunit;

namespace Nova.Tests;

public sealed class PowerPolicyIntegrationTests
{
    private const string PrimaryMonitor = @"\\.\DISPLAY1";
    private const string SecondaryMonitor = @"\\.\DISPLAY2";

    [Fact]
    public void PowerManager_ChargerConnected_YieldsPerformanceByDefault()
    {
        var pm = new PowerManager();
        pm.UpdateInputs(i => i with
        {
            OnBattery = false,
            BatteryPct = 100,
            ForegroundBusy = new Dictionary<string, bool> { [PrimaryMonitor] = false }
        });

        var profile = pm.GetProfileForMonitor(PrimaryMonitor);
        Assert.Equal(PowerProfile.Performance, profile);
    }

    [Theory]
    [InlineData(90, PowerProfile.Balanced)]
    [InlineData(45, PowerProfile.BalancedLite)]
    [InlineData(20, PowerProfile.Eco)]
    [InlineData(10, PowerProfile.Suspended)]
    public void PowerManager_BatteryThresholds_ApplyProfilesAccurately(int batteryPct, PowerProfile expected)
    {
        var pm = new PowerManager();
        pm.UpdateInputs(i => i with
        {
            OnBattery = true,
            BatteryPct = batteryPct,
            ForegroundBusy = new Dictionary<string, bool> { [PrimaryMonitor] = false }
        });

        var profile = pm.GetProfileForMonitor(PrimaryMonitor);
        Assert.Equal(expected, profile);
    }

    [Fact]
    public void PowerManager_ChargerNeverOverridesFullscreenPause_T30()
    {
        var pm = new PowerManager();

        // AC power is connected, but PrimaryMonitor has a fullscreen application active
        pm.UpdateInputs(i => i with
        {
            OnBattery = false,
            BatteryPct = 100,
            PauseOnFullscreen = true,
            ForegroundBusy = new Dictionary<string, bool>
            {
                [PrimaryMonitor] = true,
                [SecondaryMonitor] = false
            }
        });

        // T-30 Invariant: Fullscreen suspension MUST NOT be overridden by charger
        Assert.Equal(PowerProfile.Suspended, pm.GetProfileForMonitor(PrimaryMonitor));

        // Secondary monitor without fullscreen runs at Performance
        Assert.Equal(PowerProfile.Performance, pm.GetProfileForMonitor(SecondaryMonitor));
    }

    [Fact]
    public void PowerManager_ChargerNeverOverridesLockPause_T30()
    {
        var pm = new PowerManager();

        // AC power connected, but session is locked
        pm.UpdateInputs(i => i with
        {
            OnBattery = false,
            BatteryPct = 100,
            SessionLocked = true,
            ForegroundBusy = new Dictionary<string, bool> { [PrimaryMonitor] = false }
        });

        // T-30 Invariant: Lock suspension MUST NOT be overridden by charger
        Assert.Equal(PowerProfile.Suspended, pm.GetProfileForMonitor(PrimaryMonitor));
    }

    [Fact]
    public void PowerManager_ManualPause_OverridesChargerAndBattery()
    {
        var pm = new PowerManager();

        pm.UpdateInputs(i => i with
        {
            OnBattery = false,
            ManualPause = true,
            ForegroundBusy = new Dictionary<string, bool> { [PrimaryMonitor] = false }
        });

        Assert.Equal(PowerProfile.Suspended, pm.GetProfileForMonitor(PrimaryMonitor));
    }

    [Fact]
    public void PowerManager_DisplayOff_SuspendsImmediately()
    {
        var pm = new PowerManager();

        pm.UpdateInputs(i => i with
        {
            OnBattery = false,
            DisplayOff = true,
            ForegroundBusy = new Dictionary<string, bool> { [PrimaryMonitor] = false }
        });

        Assert.Equal(PowerProfile.Suspended, pm.GetProfileForMonitor(PrimaryMonitor));
    }

    [Fact]
    public void PowerManager_EnergySaver_CapsAtEco()
    {
        var pm = new PowerManager();

        pm.UpdateInputs(i => i with
        {
            OnBattery = true,
            BatteryPct = 95, // Would normally be Balanced
            EnergySaverActive = true,
            ForegroundBusy = new Dictionary<string, bool> { [PrimaryMonitor] = false }
        });

        Assert.Equal(PowerProfile.Eco, pm.GetProfileForMonitor(PrimaryMonitor));
    }

    [Fact]
    public void PowerManager_ProfileChangedEvent_CarriesExplanatoryReasons()
    {
        var pm = new PowerManager();
        string? changedMonitor = null;
        PowerProfile? changedProfile = null;
        IReadOnlyList<string>? reasonsList = null;

        pm.ProfileChanged += (m, p, r) =>
        {
            changedMonitor = m;
            changedProfile = p;
            reasonsList = r;
        };

        pm.UpdateInputs(i => i with
        {
            OnBattery = true,
            BatteryPct = 20,
            ForegroundBusy = new Dictionary<string, bool> { [PrimaryMonitor] = false }
        });

        Assert.Equal(PrimaryMonitor, changedMonitor);
        Assert.Equal(PowerProfile.Eco, changedProfile);
        Assert.NotNull(reasonsList);
        Assert.Contains("battery_20pct", reasonsList);
        Assert.Contains("battery_below_eco_threshold", reasonsList);
    }
}
