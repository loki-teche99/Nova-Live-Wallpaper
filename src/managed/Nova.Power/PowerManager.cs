// Nova.Power – PowerManager and policy coordinator
// Blueprint: Section 8 – Adaptive power engine

using Nova.Contracts;
using Nova.Core.Power;

namespace Nova.Power;

public sealed class PowerManager
{
    private PolicyInputs _currentInputs = new();
    private readonly Dictionary<string, PowerProfile> _activeProfiles = new();
    private readonly Lock _lock = new();

    public event Action<string, PowerProfile, IReadOnlyList<string>>? ProfileChanged;

    public PolicyInputs CurrentInputs
    {
        get { lock (_lock) { return _currentInputs; } }
    }

    public void UpdateInputs(Func<PolicyInputs, PolicyInputs> updateFunc)
    {
        List<(string Monitor, PowerProfile Profile, List<string> Reasons)> changes = [];

        lock (_lock)
        {
            _currentInputs = updateFunc(_currentInputs);

            foreach (var monitorKey in _currentInputs.ForegroundBusy.Keys)
            {
                var newProfile = PolicyEngine.Decide(_currentInputs, monitorKey);
                if (!_activeProfiles.TryGetValue(monitorKey, out var oldProfile) || oldProfile != newProfile)
                {
                    _activeProfiles[monitorKey] = newProfile;
                    var reasons = DetermineReasons(_currentInputs, monitorKey, newProfile);
                    changes.Add((monitorKey, newProfile, reasons));
                }
            }
        }

        foreach (var (monitor, profile, reasons) in changes)
        {
            ProfileChanged?.Invoke(monitor, profile, reasons);
        }
    }

    public PowerProfile GetProfileForMonitor(string monitorKey)
    {
        lock (_lock)
        {
            return _activeProfiles.TryGetValue(monitorKey, out var p) ? p : PolicyEngine.Decide(_currentInputs, monitorKey);
        }
    }

    private static List<string> DetermineReasons(PolicyInputs inputs, string monitorKey, PowerProfile profile)
    {
        var reasons = new List<string>();
        if (inputs.SystemSuspending) reasons.Add("system_suspending");
        if (inputs.SessionLocked) reasons.Add("session_locked");
        if (inputs.RemoteSession) reasons.Add("remote_session");
        if (inputs.DisplayOff) reasons.Add("display_off");
        if (inputs.ManualPause) reasons.Add("manual_pause");
        if (inputs.AutoPauseMode != "Never" && inputs.ForegroundBusy.TryGetValue(monitorKey, out var busy) && busy)
            reasons.Add("foreground_app_active");
        if (inputs.OnBattery)
        {
            reasons.Add($"battery_{inputs.BatteryPct}pct");
            if (inputs.BatteryPct < inputs.PauseBelow) reasons.Add("battery_below_pause_threshold");
            else if (inputs.BatteryPct < inputs.EcoBelow) reasons.Add("battery_below_eco_threshold");
            else if (inputs.BatteryPct < inputs.ReduceBelow) reasons.Add("battery_below_reduce_threshold");
        }
        else
        {
            reasons.Add("ac_power");
        }
        if (inputs.EnergySaverActive) reasons.Add("energy_saver_active");

        return reasons;
    }
}
