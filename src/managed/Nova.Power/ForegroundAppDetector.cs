// Nova.Power – Event-driven Win32 Foreground and Fullscreen Application Detector
// Blueprint: Section 8 – Adaptive power engine, Section 9 – Foreground/Fullscreen detection, T-30 to T-35

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Nova.Core.Desktop;

namespace Nova.Power;

[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed class ForegroundAppDetector : IDisposable
{
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint EVENT_SYSTEM_MINIMIZESTART = 0x0016;
    private const uint EVENT_SYSTEM_MINIMIZEEND = 0x0017;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint WM_QUIT = 0x0012;

    private static readonly HashSet<string> ShellClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "Windows.UI.Core.CoreWindow",
        "DV2ControlHost",
        "XamlExplorerHostIslandWindow"
    };

    private delegate void WinEventDelegate(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hWnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime);

    private readonly WinEventDelegate _winEventProc;
    private readonly Lock _lock = new();
    private readonly Timer _debounceTimer;
    private Thread? _hookThread;
    private uint _hookThreadId;
    private IntPtr _hHook = IntPtr.Zero;
    private bool _disposed;
    private string _autoPauseMode = "WhenAppActive";

    private Dictionary<string, bool> _lastBusyState = new(StringComparer.OrdinalIgnoreCase);
    private string? _lastProcessName;

    public event Action<IReadOnlyDictionary<string, bool>>? ForegroundBusyChanged;
    public event Action<IReadOnlyDictionary<string, bool>, string?>? ForegroundStateChanged;

    public string? ActiveProcessName
    {
        get { lock (_lock) return _lastProcessName; }
    }

    public string AutoPauseMode
    {
        get { lock (_lock) return _autoPauseMode; }
        set
        {
            lock (_lock) _autoPauseMode = value;
            TriggerDebouncedEvaluation();
        }
    }

    public ForegroundAppDetector(string initialAutoPauseMode = "WhenAppActive")
    {
        _autoPauseMode = initialAutoPauseMode;
        _winEventProc = OnWinEvent;
        _debounceTimer = new Timer(OnDebounceTimerElapsed, null, Timeout.Infinite, Timeout.Infinite);

        StartHookThread();
    }

    private void StartHookThread()
    {
        using var readyEvt = new ManualResetEventSlim(false);

        _hookThread = new Thread(() =>
        {
            _hookThreadId = GetCurrentThreadId();

            _hHook = SetWinEventHook(
                EVENT_SYSTEM_FOREGROUND,
                EVENT_SYSTEM_MINIMIZEEND,
                IntPtr.Zero,
                _winEventProc,
                0,
                0,
                WINEVENT_OUTOFCONTEXT);

            readyEvt.Set();

            while (GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
            {
                TranslateMessage(ref msg);
                DispatchMessage(ref msg);
            }

            if (_hHook != IntPtr.Zero)
            {
                UnhookWinEvent(_hHook);
                _hHook = IntPtr.Zero;
            }
        })
        {
            IsBackground = true,
            Name = "Nova_ForegroundAppDetector_HookThread"
        };

        _hookThread.SetApartmentState(ApartmentState.STA);
        _hookThread.Start();

        readyEvt.Wait(TimeSpan.FromSeconds(2));
    }

    private void OnWinEvent(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hWnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime)
    {
        // Coalesce / debounce rapid bursts (e.g. Alt+Tab, minimize/restore) to 250ms
        TriggerDebouncedEvaluation();
    }

    public void TriggerDebouncedEvaluation()
    {
        if (_disposed) return;
        try
        {
            _debounceTimer.Change(250, Timeout.Infinite);
        }
        catch (ObjectDisposedException) { }
    }

    private void OnDebounceTimerElapsed(object? state)
    {
        if (_disposed) return;

        try
        {
            var (current, procName) = EvaluateCurrentStateWithProcess();
            bool changed = false;

            lock (_lock)
            {
                if (!string.Equals(_lastProcessName, procName, StringComparison.OrdinalIgnoreCase))
                {
                    changed = true;
                    _lastProcessName = procName;
                }

                if (_lastBusyState.Count != current.Count)
                {
                    changed = true;
                }
                else
                {
                    foreach (var (k, v) in current)
                    {
                        if (!_lastBusyState.TryGetValue(k, out var oldV) || oldV != v)
                        {
                            changed = true;
                            break;
                        }
                    }
                }

                if (changed)
                {
                    _lastBusyState = new Dictionary<string, bool>(current, StringComparer.OrdinalIgnoreCase);
                }
            }

            if (changed)
            {
                ForegroundStateChanged?.Invoke(current, procName);
                ForegroundBusyChanged?.Invoke(current);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ForegroundAppDetector] Evaluation failed: {ex.Message}");
        }
    }

    public (Dictionary<string, bool> busyMap, string? processName) EvaluateCurrentStateWithProcess()
    {
        string mode;
        lock (_lock) mode = _autoPauseMode;

        var result = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        IntPtr foregroundHwnd = GetForegroundWindow();
        if (foregroundHwnd == IntPtr.Zero)
        {
            // No foreground window -> desktop is visible
            result[@"\\.\DISPLAY1"] = false;
            return (result, null);
        }

        string? procName = GetProcessNameFromHwnd(foregroundHwnd);
        var className = GetClassNameString(foregroundHwnd);

        // If foreground is desktop, taskbar, or start menu -> NOT busy
        if (ShellClasses.Contains(className))
        {
            result[@"\\.\DISPLAY1"] = false;
            return (result, procName);
        }

        // If foreground is NOVA application itself -> NOT busy (do not suspend wallpaper while user configures it)
        if (!string.IsNullOrEmpty(procName) &&
            (procName.Equals("Nova.App", StringComparison.OrdinalIgnoreCase) ||
             procName.Equals("Nova.App.exe", StringComparison.OrdinalIgnoreCase) ||
             procName.Equals("Nova.Agent", StringComparison.OrdinalIgnoreCase) ||
             procName.Equals("Nova.Agent.exe", StringComparison.OrdinalIgnoreCase) ||
             procName.Equals("nova-renderer", StringComparison.OrdinalIgnoreCase) ||
             procName.Equals("nova-renderer.exe", StringComparison.OrdinalIgnoreCase) ||
             procName.Contains("NOVALiveWallpapers", StringComparison.OrdinalIgnoreCase) ||
             procName.Contains("Nova", StringComparison.OrdinalIgnoreCase)))
        {
            result[@"\\.\DISPLAY1"] = false;
            return (result, procName);
        }

        // If mode is Never, wallpaper should never pause due to foreground apps
        if (string.Equals(mode, "Never", StringComparison.OrdinalIgnoreCase))
        {
            result[@"\\.\DISPLAY1"] = false;
            return (result, procName);
        }

        // Windowed check: is window minimized?
        if (IsIconic(foregroundHwnd))
        {
            result[@"\\.\DISPLAY1"] = false;
            return (result, procName);
        }

        // If mode is WhenMaximizedOrFullscreen:
        if (string.Equals(mode, "WhenMaximizedOrFullscreen", StringComparison.OrdinalIgnoreCase))
        {
            // Check SHQueryUserNotificationState or window bounds
            bool isFullscreenOrMax = IsWindowCoveringMonitor(foregroundHwnd);
            result[@"\\.\DISPLAY1"] = isFullscreenOrMax;
            return (result, procName);
        }

        // Default mode: WhenAppActive -> Any active non-shell application in foreground pauses wallpaper
        result[@"\\.\DISPLAY1"] = true;
        return (result, procName);
    }

    public Dictionary<string, bool> EvaluateCurrentState()
    {
        return EvaluateCurrentStateWithProcess().busyMap;
    }

    private static bool IsWindowCoveringMonitor(IntPtr hWnd)
    {
        if (NativePowerMethods.SHQueryUserNotificationState(out var state) == 0)
        {
            if (state is QueryUserNotificationState.RunningD3DFullScreen
                      or QueryUserNotificationState.Busy
                      or QueryUserNotificationState.PresentationMode)
            {
                return true;
            }
        }

        if (IsZoomed(hWnd))
        {
            return true;
        }

        IntPtr hMonitor = MonitorFromWindow(hWnd, MONITOR_DEFAULTTONEAREST);
        if (hMonitor != IntPtr.Zero)
        {
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfo(hMonitor, ref mi) && GetWindowRect(hWnd, out var wr))
            {
                if (wr.Left <= mi.rcMonitor.Left &&
                    wr.Top <= mi.rcMonitor.Top &&
                    wr.Right >= mi.rcMonitor.Right &&
                    wr.Bottom >= mi.rcMonitor.Bottom)
                {
                    return true;
                }
            }
        }

        return false;
    }

    public static string GetClassNameString(IntPtr hWnd)
    {
        var sb = new StringBuilder(256);
        GetClassName(hWnd, sb, sb.Capacity);
        return sb.ToString();
    }

    public static string? GetProcessNameFromHwnd(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero) return null;
        try
        {
            GetWindowThreadProcessId(hWnd, out var pid);
            if (pid != 0)
            {
                using var proc = Process.GetProcessById((int)pid);
                return proc.ProcessName;
            }
        }
        catch
        {
            // Process might have terminated or lack permissions
        }
        return null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _debounceTimer.Dispose();

        if (_hookThreadId != 0)
        {
            PostThreadMessage(_hookThreadId, WM_QUIT, UIntPtr.Zero, IntPtr.Zero);
            _hookThread?.Join(1000);
        }
    }

    #region Win32 P/Invoke

    private const uint MONITOR_DEFAULTTONEAREST = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(
        uint eventMin,
        uint eventMax,
        IntPtr hmodWinEventProc,
        WinEventDelegate lpfnWinEventProc,
        uint idProcess,
        uint idThread,
        uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    [DllImport("user32.dll")]
    private static extern int GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage([In] ref MSG lpMsg);

    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessage([In] ref MSG lpmsg);

    [DllImport("user32.dll")]
    private static extern bool PostThreadMessage(uint idThread, uint msg, UIntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public UIntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int pt_x;
        public int pt_y;
    }

    #endregion
}
