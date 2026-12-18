// Nova.Power – Native Win32 Fullscreen and Battery Detectors
// Blueprint: Section 8 – Adaptive power engine, Section 9 – Fullscreen detection, T-30 to T-35

using System.Runtime.InteropServices;
using Nova.Core.Desktop;

namespace Nova.Power;

public enum QueryUserNotificationState
{
    NotPresent = 1,
    Busy = 2,
    RunningD3DFullScreen = 3,
    PresentationMode = 4,
    AcceptsNotifications = 5,
    QuietTime = 6,
    App = 7
}

[StructLayout(LayoutKind.Sequential)]
public struct SystemPowerStatus
{
    public byte ACLineStatus;          // 0 = Battery, 1 = AC, 255 = Unknown
    public byte BatteryFlag;
    public byte BatteryLifePercent;     // 0 - 100, or 255 if unknown
    public byte SystemStatusFlag;       // 1 = Energy Saver active
    public int BatteryLifeTime;
    public int BatteryFullLifeTime;

    public bool IsOnBattery => ACLineStatus == 0;
    public bool IsEnergySaverActive => SystemStatusFlag == 1;
    public int? BatteryPercentage => BatteryLifePercent <= 100 ? BatteryLifePercent : null;
}

public static class NativePowerMethods
{
    [DllImport("shell32.dll")]
    public static extern int SHQueryUserNotificationState(out QueryUserNotificationState pquns);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool GetSystemPowerStatus(out SystemPowerStatus sps);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    public static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder lpClassName, int nMaxCount);
}

public sealed class FullscreenDetector
{
    private static readonly HashSet<string> ShellClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd"
    };

    /// <summary>
    /// Checks if a fullscreen application (game, D3D app, presentation, or maximized borderless window)
    /// is covering the given monitor bounds.
    /// </summary>
    public static bool IsFullscreenActive(RECT monitorBounds)
    {
        // 1. Check SHQueryUserNotificationState
        if (NativePowerMethods.SHQueryUserNotificationState(out var state) == 0)
        {
            if (state is QueryUserNotificationState.RunningD3DFullScreen
                      or QueryUserNotificationState.Busy
                      or QueryUserNotificationState.PresentationMode)
            {
                return true;
            }
        }

        // 2. Check foreground window bounds
        var foregroundHwnd = NativePowerMethods.GetForegroundWindow();
        if (foregroundHwnd == IntPtr.Zero) return false;

        var sb = new System.Text.StringBuilder(256);
        NativePowerMethods.GetClassName(foregroundHwnd, sb, sb.Capacity);
        var className = sb.ToString();

        // Desktop and taskbar are never considered fullscreen obstructions
        if (ShellClasses.Contains(className)) return false;

        if (NativePowerMethods.GetWindowRect(foregroundHwnd, out var windowRect))
        {
            // If window bounds completely cover the monitor rectangle
            if (windowRect.Left <= monitorBounds.Left &&
                windowRect.Top <= monitorBounds.Top &&
                windowRect.Right >= monitorBounds.Right &&
                windowRect.Bottom >= monitorBounds.Bottom)
            {
                return true;
            }
        }

        return false;
    }
}

public sealed class BatteryDetector
{
    public static SystemPowerStatus? QueryStatus()
    {
        if (NativePowerMethods.GetSystemPowerStatus(out var sps))
        {
            return sps;
        }
        return null;
    }
}
