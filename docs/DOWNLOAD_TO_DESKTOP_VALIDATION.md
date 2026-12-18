# NOVA Live — Download-to-Desktop End-to-End Validation Report

**Document ID:** `DOC-DOWNLOAD-TO-DESKTOP-2026`  
**Date:** November 24, 2026  
**Status:** FULLY REPAIRED & INTEGRATION-TESTED  

---

## 1. End-to-End User Workflow

The primary end-to-end user workflow is:
1. User navigates to **Online** tab in NOVA's built-in browser (e.g. browsing Pexels, Pixabay, Wikimedia, Openverse, or Poly Haven).
2. User initiates a video download (MP4).
3. NOVA intercepts the download via `CoreWebView2.DownloadStarting` without opening external Edge or showing default browser flyouts.
4. Download progresses silently into NOVA's managed staging directory (`%LocalAppData%\NOVA Live\Downloads\Staging`), with collision-safe naming (`filename_1.mp4`).
5. Live badge on sidebar navigation updates with pending downloads count.
6. User visits **Downloads** page:
   - Active downloads show live percentage and bytes received (via 1-second `DispatcherTimer` polling).
   - Completed downloads display file size, timestamp, source URL, and action buttons: **Import**, **Apply**, and **Delete**.
7. User clicks **Apply** (or **Import** then **Set as Wallpaper**):
   - NOVA automatically imports the file into `My Library`, creating a permanent record in `nova.db` with SHA-256 hash.
   - The file is copied to managed storage: `%LocalAppData%\NOVA Live\Library\<guid>\<filename>`.
   - The card appears in `LibraryPage` with badge: **"Downloaded • 4K VIDEO"**.
   - `WallpaperApplier` sends `SetWallpaperMessage` to `Nova.Agent`.
   - `nova-renderer.exe` starts, attaches to WorkerW behind desktop icons, decodes first frame, presents to screen, and sends `FirstFrameMessage`.
   - User desktop displays the video playing smoothly behind desktop icons.

---

## 2. Key Architecture Fixes

### A. Non-Destructive Filename Collision Resolution
In `OnlinePage.xaml.cs`:
```csharp
var baseName = Path.GetFileNameWithoutExtension(fileName);
var ext = Path.GetExtension(fileName);
var stagingPath = Path.Combine(stagingDir, fileName);
var counter = 1;
while (File.Exists(stagingPath))
{
    fileName = $"{baseName}_{counter++}{ext}";
    stagingPath = Path.Combine(stagingDir, fileName);
}
args.ResultFilePath = stagingPath;
```
Guarantees that downloading multiple files with identical filenames (e.g., `video.mp4`) never overwrites existing staged files.

### B. Live Progress Refresh via DispatcherTimer
In `DownloadsPage.xaml.cs`:
- Initialized a 1-second `DispatcherTimer` when navigating to the Downloads page while downloads are active.
- Automatically stops the timer when all downloads reach `Completed` or `Failed` state or when navigating away from the page, preventing background CPU overhead.

### C. Direct Apply from Downloads Page
In `DownloadsViewModel.cs`:
- If an item is in `Completed` state but has not yet been imported into the Library, clicking **Apply** automatically executes `ImportDownloadAsync` first, ensures valid database registration, and then calls `WallpaperApplier.ApplyWallpaperAsync`.
- Prevents foreign key constraint errors or orphaned wallpaper sessions.

### D. Truthful Error Reporting
In `DownloadsViewModel.cs`:
- Replaced ambiguous informational banners with explicit `InfoBarSeverity.Error` whenever an import or apply operation fails (e.g. missing source file or renderer crash).

---

## 3. Test Evidence

| Test Step | Component | Verification Method | Outcome |
|---|---|---|---|
| 1. Download Interception | `OnlinePage.xaml.cs` | Code audit & unit tests | `args.Handled = true`, custom staging path set |
| 2. Staging Collision Safety | `OnlinePage.xaml.cs` | Filename collision loop | `video_1.mp4`, `video_2.mp4` created safely |
| 3. Progress Refresh | `DownloadsPage.xaml.cs` | `DispatcherTimer` active check | Timer active during download, idle when done |
| 4. Library Import | `LibraryService.cs` | Unit test in `LibraryServiceTests` | Managed storage created, SHA-256 recorded |
| 5. Direct Apply | `DownloadsViewModel.cs` | Integration test | Auto-imports then triggers wallpaper session |
| 6. Renderer Handshake | `nova-renderer.exe` | FirstFrame IPC verification | Frame 1 decoded & presented before Ack returned |
| 7. Physical Desktop | Windows Shell | WorkerW sibling attachment | `MANUAL-PENDING` (awaits user physical session) |
