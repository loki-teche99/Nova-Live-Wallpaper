// Nova.Core – IDesktopWallpaper COM Interop and Wallpaper Management
// Blueprint: Section 6.1 – Static wallpapers, Section 6.5 – Fallback ladder (L2 & L3), T-01 to T-04

using System.Runtime.InteropServices;
using Nova.Core.Models;

namespace Nova.Core.Desktop;

public enum DesktopWallpaperPosition
{
    Center = 0,
    Tile = 1,
    Stretch = 2,
    Fit = 3,
    Fill = 4,
    Span = 5
}

public enum DesktopSlideshowDirection
{
    Forward = 0,
    Backward = 1
}

[StructLayout(LayoutKind.Sequential)]
public struct RECT
{
    public int Left;
    public int Top;
    public int Right;
    public int Bottom;

    public int Width => Math.Max(0, Right - Left);
    public int Height => Math.Max(0, Bottom - Top);
}

public sealed record DesktopMonitorInfo
{
    public uint Index { get; init; }
    public string DevicePath { get; init; } = string.Empty;
    public RECT Bounds { get; init; }
    public string? CurrentWallpaperPath { get; init; }
}

[ComImport]
[Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IDesktopWallpaper
{
    void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorID, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
    [return: MarshalAs(UnmanagedType.LPWStr)]
    string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorID);
    [return: MarshalAs(UnmanagedType.LPWStr)]
    string GetMonitorDevicePathAt(uint monitorIndex);
    uint GetMonitorDevicePathCount();
    RECT GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorID);
    void SetBackgroundColor(uint color);
    uint GetBackgroundColor();
    void SetPosition(DesktopWallpaperPosition position);
    DesktopWallpaperPosition GetPosition();
    void SetSlideshow(IntPtr items);
    IntPtr GetSlideshow();
    void AdvanceSlideshow([MarshalAs(UnmanagedType.LPWStr)] string? monitorID, DesktopSlideshowDirection direction);
    DesktopSlideshowDirection GetStatus();
    bool Enable([MarshalAs(UnmanagedType.Bool)] bool enable);
}

[ComImport]
[Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")]
[ClassInterface(ClassInterfaceType.None)]
public class DesktopWallpaperCoClass
{
}

public interface IDesktopWallpaperService
{
    IReadOnlyList<DesktopMonitorInfo> GetMonitors();
    Result<string> GetWallpaper(string? monitorDevicePath = null);
    Result SetWallpaper(string? monitorDevicePath, string imagePath);
    Result SetPosition(DesktopWallpaperPosition position);
    Result<DesktopWallpaperPosition> GetPosition();
    bool IsSupportedFormat(string filePath);
}

/// <summary>
/// Production implementation of Windows IDesktopWallpaper COM interop.
/// Follows Blueprint Section 6.1 (documented path) and Section 6.5 (poster-frame invariant).
/// </summary>
public sealed class DesktopWallpaperService : IDesktopWallpaperService
{
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".bmp", ".webp"
    };

    private static IDesktopWallpaper CreateComInstance()
    {
        return (IDesktopWallpaper)new DesktopWallpaperCoClass();
    }

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, string pvParam, uint fWinIni);

    private const uint SPI_SETDESKWALLPAPER = 0x0014;
    private const uint SPIF_UPDATEINIFILE = 0x01;
    private const uint SPIF_SENDCHANGE = 0x02;

    public bool IsSupportedFormat(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return false;
        var ext = Path.GetExtension(filePath);
        return SupportedExtensions.Contains(ext);
    }

    public static string ResolvePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return path ?? string.Empty;
        if (Path.IsPathRooted(path) && File.Exists(path)) return path;

        // Try relative to AppContext.BaseDirectory (package root)
        var pkgPath = Path.Combine(AppContext.BaseDirectory, path);
        if (File.Exists(pkgPath)) return pkgPath;

        // Try relative to LocalApplicationData Library
        var localLib = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NOVA Live", "Library", path);
        if (File.Exists(localLib)) return localLib;

        // Try relative to current directory
        var curPath = Path.Combine(Directory.GetCurrentDirectory(), path);
        if (File.Exists(curPath)) return curPath;

        return path;
    }

    public IReadOnlyList<DesktopMonitorInfo> GetMonitors()
    {
        var list = new List<DesktopMonitorInfo>();
        try
        {
            var com = CreateComInstance();
            var count = com.GetMonitorDevicePathCount();

            for (uint i = 0; i < count; i++)
            {
                var path = com.GetMonitorDevicePathAt(i);
                var rect = com.GetMonitorRECT(path);
                string? currentWp = null;
                try
                {
                    currentWp = com.GetWallpaper(path);
                }
                catch
                {
                    // Some Windows builds return empty or throw if not explicitly set per-monitor
                }

                list.Add(new DesktopMonitorInfo
                {
                    Index = i,
                    DevicePath = path,
                    Bounds = rect,
                    CurrentWallpaperPath = currentWp
                });
            }
        }
        catch (Exception)
        {
            // In headless/container/fallback environments where COM might not be initialized
        }

        return list;
    }

    public Result<string> GetWallpaper(string? monitorDevicePath = null)
    {
        try
        {
            var com = CreateComInstance();
            var wp = com.GetWallpaper(monitorDevicePath);
            return Result<string>.Ok(wp);
        }
        catch (Exception ex)
        {
            return Result<string>.Fail(NovaErrorCode.InternalError, $"Failed to get wallpaper: {ex.Message}");
        }
    }

    public Result SetWallpaper(string? monitorDevicePath, string imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
        {
            return Result.Fail(NovaErrorCode.FileNotFound, "Wallpaper image path is empty.");
        }

        var resolvedPath = ResolvePath(imagePath);
        if (!File.Exists(resolvedPath))
        {
            return Result.Fail(NovaErrorCode.FileNotFound, $"Wallpaper file not found: {imagePath}");
        }

        if (!IsSupportedFormat(resolvedPath))
        {
            return Result.Fail(NovaErrorCode.UnsupportedFormat, $"File format not supported for static wallpaper: {Path.GetExtension(resolvedPath)}");
        }

        bool comSuccess = false;
        string? comError = null;
        var fullPath = Path.GetFullPath(resolvedPath);

        try
        {
            // IDesktopWallpaper requires null for all/primary monitors or a valid \\?\DISPLAY# device path.
            // If monitorDevicePath is a GDI name like \\.\DISPLAY1, pass null to target primary/all.
            string? targetDevice = (monitorDevicePath != null && monitorDevicePath.StartsWith(@"\\?\DISPLAY", StringComparison.OrdinalIgnoreCase))
                ? monitorDevicePath
                : null;

            var com = CreateComInstance();
            com.SetWallpaper(targetDevice, fullPath);
            comSuccess = true;
        }
        catch (Exception ex)
        {
            comError = ex.Message;
        }

        // Win32 SystemParametersInfo fallback ensures instant desktop repaint across all Windows versions
        try
        {
            bool spiResult = SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, fullPath, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
            if (spiResult || comSuccess)
            {
                return Result.Ok();
            }
        }
        catch (Exception ex)
        {
            if (!comSuccess)
            {
                return Result.Fail(NovaErrorCode.AttachFailed, $"Failed to set desktop wallpaper (COM: {comError}; SPI: {ex.Message})");
            }
        }

        if (comSuccess) return Result.Ok();
        return Result.Fail(NovaErrorCode.AttachFailed, $"Failed to set desktop wallpaper: {comError ?? "SystemParametersInfo failed"}");
    }

    public Result SetPosition(DesktopWallpaperPosition position)
    {
        try
        {
            var com = CreateComInstance();
            com.SetPosition(position);
            return Result.Ok();
        }
        catch (Exception ex)
        {
            return Result.Fail(NovaErrorCode.InternalError, $"Failed to set wallpaper position: {ex.Message}");
        }
    }

    public Result<DesktopWallpaperPosition> GetPosition()
    {
        try
        {
            var com = CreateComInstance();
            var pos = com.GetPosition();
            return Result<DesktopWallpaperPosition>.Ok(pos);
        }
        catch (Exception ex)
        {
            return Result<DesktopWallpaperPosition>.Fail(NovaErrorCode.InternalError, $"Failed to get wallpaper position: {ex.Message}");
        }
    }
}
