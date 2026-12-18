Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Threading;
using System.Runtime.InteropServices;

public class WinStationTest {
    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr OpenDesktop(string lpszDesktop, uint dwFlags, bool fInherit, uint dwDesiredAccess);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetThreadDesktop(IntPtr hDesktop);

    [DllImport("user32.dll")]
    public static extern bool CloseDesktop(IntPtr hDesktop);

    [DllImport("user32.dll")]
    public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

    [DllImport("user32.dll")]
    public static extern IntPtr FindWindowEx(IntPtr parentHandle, IntPtr childAfter, string className, string windowTitle);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr hWnd);

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT {
        public int Left, Top, Right, Bottom;
    }

    public static void InspectWorkers() {
        IntPtr hDesk = OpenDesktop("Default", 0, false, 0x01FF);
        Thread t = new Thread(() => {
            SetThreadDesktop(hDesk);
            IntPtr progman = FindWindow("Progman", null);
            IntPtr defView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            RECT r;
            GetWindowRect(progman, out r);
            Console.WriteLine("Progman 0x" + progman.ToString("X") + " Rect: [" + r.Left + "," + r.Top + "," + r.Right + "," + r.Bottom + "] Visible: " + IsWindowVisible(progman) + " DefView: 0x" + defView.ToString("X"));

            IntPtr cur = IntPtr.Zero;
            while ((cur = FindWindowEx(IntPtr.Zero, cur, "WorkerW", null)) != IntPtr.Zero) {
                GetWindowRect(cur, out r);
                IntPtr dv = FindWindowEx(cur, IntPtr.Zero, "SHELLDLL_DefView", null);
                Console.WriteLine("WorkerW 0x" + cur.ToString("X") + " Rect: [" + r.Left + "," + r.Top + "," + r.Right + "," + r.Bottom + "] Visible: " + IsWindowVisible(cur) + (dv != IntPtr.Zero ? " (Contains DefView)" : ""));
            }
        });
        t.Start();
        t.Join();
        CloseDesktop(hDesk);
    }
}
"@

[WinStationTest]::InspectWorkers()
