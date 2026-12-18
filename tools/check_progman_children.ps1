Add-Type -TypeDefinition @"
using System;
using System.Text;
using System.Threading;
using System.Runtime.InteropServices;

public class ProgmanChildren {
    [DllImport("user32.dll")]
    public static extern IntPtr OpenDesktop(string lpszDesktop, uint dwFlags, bool fInherit, uint dwDesiredAccess);

    [DllImport("user32.dll")]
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

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    public static void InspectProgman() {
        IntPtr hDesk = OpenDesktop("Default", 0, false, 0x01FF);
        Thread t = new Thread(() => {
            SetThreadDesktop(hDesk);
            IntPtr progman = FindWindow("Progman", null);
            Console.WriteLine("Children of Progman (0x" + progman.ToString("X") + "):");

            IntPtr child = IntPtr.Zero;
            while ((child = FindWindowEx(progman, child, null, null)) != IntPtr.Zero) {
                StringBuilder sb = new StringBuilder(256);
                GetClassName(child, sb, 256);
                RECT r;
                GetWindowRect(child, out r);
                Console.WriteLine("  Child: 0x" + child.ToString("X") + " Class: " + sb.ToString() + " Rect: [" + r.Left + "," + r.Top + "," + r.Right + "," + r.Bottom + "]");
            }
        });
        t.Start();
        t.Join();
        CloseDesktop(hDesk);
    }
}
"@

[ProgmanChildren]::InspectProgman()
