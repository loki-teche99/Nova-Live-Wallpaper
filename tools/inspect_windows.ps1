Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Threading;
using System.Runtime.InteropServices;

public class DesktopDiscoveryTest {
    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr OpenInputDesktop(uint dwFlags, bool fInherit, uint dwDesiredAccess);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr OpenDesktop(string lpszDesktop, uint dwFlags, bool fInherit, uint dwDesiredAccess);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetThreadDesktop(IntPtr hDesktop);

    [DllImport("user32.dll")]
    public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

    [DllImport("user32.dll")]
    public static extern IntPtr FindWindowEx(IntPtr parentHandle, IntPtr childAfter, string className, string windowTitle);

    [DllImport("user32.dll")]
    public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

    public static void RunDiscovery() {
        IntPtr hDesk = OpenDesktop("Default", 0, false, 0x01FF);
        Console.WriteLine("[*] Desktop Handle: 0x" + hDesk.ToString("X"));

        Thread t = new Thread(() => {
            bool setOk = SetThreadDesktop(hDesk);
            Console.WriteLine("[*] SetThreadDesktop: " + setOk);

            IntPtr progman = FindWindow("Progman", null);
            Console.WriteLine("[*] Progman HWND: 0x" + progman.ToString("X"));

            IntPtr result;
            SendMessageTimeout(progman, 0x052C, new IntPtr(0x0000000D), IntPtr.Zero, 0, 1000, out result);

            IntPtr defView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            Console.WriteLine("[*] SHELLDLL_DefView: 0x" + defView.ToString("X"));

            IntPtr workerW = FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
            Console.WriteLine("[*] WorkerW inside Progman: 0x" + workerW.ToString("X"));
        });
        t.Start();
        t.Join();
    }
}
"@

[DesktopDiscoveryTest]::RunDiscovery()
