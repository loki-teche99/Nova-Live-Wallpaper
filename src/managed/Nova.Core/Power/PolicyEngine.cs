// Nova.Core – Power policy domain model
// Blueprint: Section 8 – Adaptive power engine

namespace Nova.Core.Power;

/// <summary>
/// The five power profiles recognized by NOVA.
/// Integer value is used for ordering (higher = more capable).
/// </summary>
public enum PowerProfile
{
    Suspended = 0,
    UltraEco = 1,
    Eco = 2,
    BalancedLite = 3,
    Balanced = 4,
    Performance = 5,
}

/// <summary>
/// Budget sent to the renderer. Carries an epoch so stale updates are ignored.
/// Blueprint: Section 14.1 – SetBudget message.
/// </summary>
public sealed record RenderBudget(
    int Epoch,
    int FpsCap,
    double Scale,
    bool Audio,
    bool Paused,
    IReadOnlyList<string> Reasons)
{
    public static RenderBudget Suspended(int epoch) =>
        new(epoch, 0, 1.0, false, true, ["policy_suspended"]);

    public static RenderBudget Performance(int epoch) =>
        new(epoch, 60, 1.0, false, false, ["policy_performance"]);

    public static RenderBudget Balanced(int epoch) =>
        new(epoch, 30, 1.0, false, false, ["policy_balanced"]);

    public static RenderBudget Eco(int epoch) =>
        new(epoch, 15, 0.75, false, false, ["policy_eco"]);
}

/// <summary>
/// Snapshot of all inputs used by the PolicyEngine to decide a profile.
/// Blueprint: Section 8.1 – Inputs.
/// </summary>
public sealed record PolicyInputs
{
    public bool SystemSuspending { get; init; }
    public bool SessionLocked { get; init; }
    public bool RemoteSession { get; init; }
    public bool DisplayOff { get; init; }
    public bool ManualPause { get; init; }

    public bool OnBattery { get; init; }
    public int BatteryPct { get; init; } = 100;
    public bool EnergySaverActive { get; init; }

    // per-monitor: keyed by monitor device path
    public IReadOnlyDictionary<string, bool> ForegroundBusy { get; init; } =
        new Dictionary<string, bool>();

    // User settings that affect decisions
    public string AutoPauseMode { get; init; } = "WhenAppActive"; // "WhenAppActive" | "WhenMaximizedOrFullscreen" | "Never"
    public bool PauseOnFullscreen { get; init; } = true;
    public int PauseBelow { get; init; } = 15;
    public int EcoBelow { get; init; } = 25;
    public int ReduceBelow { get; init; } = 50;

    // Per-application custom rules
    public string? ActiveForegroundProcessName { get; init; }
    public IReadOnlySet<string> CustomPauseApps { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public IReadOnlySet<string> CustomIgnoreApps { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    // Per-wallpaper ceiling (the wallpaper's own cap)
    public PowerProfile WallpaperCeiling { get; init; } = PowerProfile.Performance;
    // Per-monitor ceiling (monitor's own cap)
    public PowerProfile MonitorCeiling { get; init; } = PowerProfile.Performance;
}

/// <summary>
/// Pure deterministic policy function.
/// Blueprint: Section 8.3 – Decide(state, settings, monitor).
/// This is the single source of truth for profile decisions.
/// Unit-tested with a table of inputs and expected outputs.
/// </summary>
public static class PolicyEngine
{
    /// <summary>
    /// Compute the effective profile for a single monitor + wallpaper combination.
    /// No side effects. No I/O. Fully testable.
    /// </summary>
    public static PowerProfile Decide(PolicyInputs inputs, string monitorKey)
    {
        // --- Hard suspend rules (cannot be overridden by later rules) ---
        if (inputs.SystemSuspending || inputs.SessionLocked || inputs.RemoteSession)
            return PowerProfile.Suspended;
        if (inputs.DisplayOff)
            return PowerProfile.Suspended;
        if (inputs.ManualPause)
            return PowerProfile.Suspended;

        // Custom pause apps: If the active foreground process is in the explicit pause list, suspend immediately
        if (!string.IsNullOrEmpty(inputs.ActiveForegroundProcessName) &&
            inputs.CustomPauseApps.Contains(inputs.ActiveForegroundProcessName))
        {
            return PowerProfile.Suspended;
        }

        // Custom ignore apps: If the active foreground process is whitelisted, bypass the foreground busy check
        bool isProcessIgnored = !string.IsNullOrEmpty(inputs.ActiveForegroundProcessName) &&
                                inputs.CustomIgnoreApps.Contains(inputs.ActiveForegroundProcessName);

        if (!isProcessIgnored && inputs.AutoPauseMode != "Never"
            && inputs.ForegroundBusy.TryGetValue(monitorKey, out var busy) && busy)
        {
            return PowerProfile.Suspended;
        }

        // --- Build the cap ---
        var cap = PowerProfile.Performance;

        if (inputs.OnBattery)
        {
            if (inputs.BatteryPct < inputs.PauseBelow)
                return PowerProfile.Suspended;

            cap = Min(cap, PowerProfile.Balanced);

            if (inputs.BatteryPct < inputs.EcoBelow)
                cap = Min(cap, PowerProfile.Eco);
            else if (inputs.BatteryPct < inputs.ReduceBelow)
                cap = Min(cap, PowerProfile.BalancedLite);
        }

        if (inputs.EnergySaverActive)
            cap = Min(cap, PowerProfile.Eco);

        // Apply wallpaper and monitor ceilings
        cap = Min(cap, inputs.WallpaperCeiling);
        cap = Min(cap, inputs.MonitorCeiling);

        return cap;
    }

    private static PowerProfile Min(PowerProfile a, PowerProfile b) =>
        a < b ? a : b;
}
