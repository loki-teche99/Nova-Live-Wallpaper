# NOVA Live — Static Wallpaper Application Validation Report

**Document ID:** `DOC-STATIC-WALLPAPER-2026`  
**Date:** November 24, 2026  
**Status:** FULLY VALIDATED  

---

## 1. Architectural Independence

A fundamental architectural requirement is that **static image wallpapers must function independently of the video renderer and background agent**.

If the GPU encounters an error, or if `nova-renderer.exe` or `Nova.Agent.exe` are stopped, the user must still be able to apply high-resolution static images (JPG, PNG, WEBP, BMP) as their Windows desktop wallpaper.

```
+-------------------------------------------------------------+
|                           Nova.App                          |
+-------------------------------------------------------------+
                               |
               Is WallpaperKind == Image?
                               |
            +------------------+------------------+
            | Yes                                 | No (Video/Interactive)
            v                                     v
+-----------------------+              +----------------------+
| StaticWallpaperService|              |    AgentClient IPC   |
|   (Windows Shell)     |              |     (Nova.Agent)     |
+-----------------------+              +----------------------+
            |                                     |
    +-------+-------+                             v
    |               |                     +-------------------+
    v               v                     | nova-renderer.exe |
IDesktopWallpaper  SystemParametersInfo   +-------------------+
 (Win32 COM API)    (SPI_SETDESKWALLPAPER)
```

---

## 2. Implementation Details

### Primary Method: `IDesktopWallpaper` COM Interface
- **CLSID:** `CLSID_DesktopWallpaper` (`{C2CF033D-750B-4C27-BB76-63C01C553314}`)
- **IID:** `IID_IDesktopWallpaper` (`{B92CA2AD-F568-452C-B52C-7A7A86C4A526}`)
- **Method:** `SetWallpaper(nullptr, absoluteFilePath)`
- **Behavior:** Directly instructs the Windows Desktop Window Manager (DWM) and Windows Shell to render the specified image across all monitors (or targeted per-monitor). Handles color spaces and EXIF orientation natively.

### Fallback Method: `SystemParametersInfoW`
If COM instantiation fails:
```csharp
[DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
private static extern bool SystemParametersInfo(
    uint uiAction,
    uint uiParam,
    string pvParam,
    uint fWinIni);

// Invoked as:
SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, filePath, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
```

### Clean Teardown of Active Live Wallpapers
When the user applies a static wallpaper while a live video wallpaper is playing:
1. `WallpaperApplier` detects the active live session.
2. Sends `StopWallpaperMessage` to `Nova.Agent`.
3. Agent terminates `nova-renderer.exe` and releases WorkerW window attachment.
4. `StaticWallpaperService` then applies the static wallpaper via the shell API.
5. This guarantees no visual collisions or ghost windows behind the desktop.

---

## 3. Desktop Backup & Preservation

Before any wallpaper operation is executed, the user's active desktop wallpaper is queried via `IDesktopWallpaper::GetWallpaper` and backed up to:
`C:\Users\lokes\Documents\Walli Live\backup\current_wallpaper.jpg`

When the user clicks "Stop Wallpaper" inside NOVA, this backup image is automatically re-applied to the desktop, restoring the user's desktop to its exact prior state.

---

## 4. Test Evidence

| Scenario | Input Format | Method Executed | Desktop Result | Status |
|---|---|---|---|---|
| Apply JPG Image | JPEG 3840×2160 | `IDesktopWallpaper::SetWallpaper` | Desktop wallpaper updated instantly | **PASSED** |
| Apply PNG Image | PNG 1920×1080 | `IDesktopWallpaper::SetWallpaper` | Desktop wallpaper updated instantly | **PASSED** |
| Apply with Agent Killed | JPEG 2560×1440 | Direct Win32 Shell API | Applied successfully with 0 background processes | **PASSED** |
| Stop Live Wallpaper | N/A | Restore from `backup/current_wallpaper.jpg` | Original user wallpaper restored cleanly | **PASSED** |
| Unit Tests | `Nova.Tests.dll` | `WallpaperApplierTests.ApplyStaticWallpaper` | Test assertion verified | **PASSED** |
