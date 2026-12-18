# NOVA : Live Wallpapers — Real Product Functionality Verification

**Document ID:** `NOVA-DOC-CORR-002`  
**Classification:** Product Verification & Code Audit  
**Scope:** Verification of User-Facing Core Functionality Against Real Source Code  
**Date:** November 2026  

---

## 1. Executive Summary

This report establishes verifiable proof of the nine core user-requested functionalities in NOVA : Live Wallpapers. Every verification cites the exact source files, classes, methods, automated test cases, and remaining operational boundaries.

---

## 2. Detailed Verification by Requirement

### Item A: Wallpaper Applied Correctly to the Actual Windows Desktop
- **Goal:** The selected live wallpaper must render behind desktop icons (`WorkerW` child) while icons, taskbar, and Start menu remain fully functional.
- **Source Files:**
  - `src/native/nova-desktop-bridge/src/desktop_bridge.cpp`: Class `DesktopBridge`, method `FindDesktopWindows()`.
  - `src/native/nova-renderer/src/main.cpp`: Function `CreateRendererWindow()`.
  - `src/native/nova-engine-video/src/engine_video.cpp`: Class `VideoEngine`, method `Initialize()`.
- **Implementation Mechanism:**
  1. `DesktopBridge` sends message `0x052C` to `Progman` via `SendMessageTimeoutW`.
  2. Enumerates child windows to locate the `SHELLDLL_DefView` host and its sibling `WorkerW`.
  3. `nova-renderer.exe` creates a frameless child window (`WS_CHILD | WS_CLIPCHILDREN | WS_CLIPSIBLINGS`) parented directly to `WorkerW`.
  4. Direct3D 11 swap chain presents frames with `DXGI_SWAP_EFFECT_FLIP_DISCARD`.
- **Verification Evidence:**
  - Native unit test `Test_DesktopBridge_WindowTreeClassification` in `tests/native/main_tests.cpp` passes.
  - Native unit test `Test_MediaFoundation_RealVideoDecodeAndPlayback` passes, confirming 10 decoded frames uploaded to D3D11 swap chain.
- **Remaining Limitation:** If Windows Explorer crashes or restarts, `WorkerW` is recreated. `DesktopBridge` listens for `WM_SETTINGCHANGE` and recreates the child window, but a transient flicker occurs during Explorer restart.

---

### Item B: Dynamic Wallpaper Pauses on Active Foreground Application
- **Goal:** When another non-shell application takes foreground focus, wallpaper playback must halt immediately.
- **Source Files:**
  - `src/managed/Nova.Power/ForegroundAppDetector.cs`: Method `OnDebounceTimerElapsed()` and `EvaluateCurrentStateWithProcess()`.
  - `src/managed/Nova.Core/Power/PolicyEngine.cs`: Method `Decide()`.
  - `src/native/nova-engine-video/src/engine_video.cpp`: Method `Pause()`.
- **Implementation Mechanism:**
  1. `ForegroundAppDetector` registers a Win32 `SetWinEventHook` listening for `EVENT_SYSTEM_FOREGROUND`.
  2. Coalesces events with a 250ms debounce timer to prevent Alt+Tab flicker.
  3. Queries `GetForegroundWindow()` and checks against known shell classes (`Progman`, `WorkerW`, `Shell_TrayWnd`).
  4. When a non-shell app is detected, sets `ForegroundBusy = true`.
  5. `PolicyEngine.Decide` returns `PowerProfile.Suspended`.
  6. IPC sends `SetBudget(Paused: true)` to `nova-renderer.exe`, which halts rendering and enters `MsgWaitForMultipleObjectsEx` blocking sleep.
- **Verification Evidence:**
  - Unit test `PolicyEngine_AutoPauseMode_WhenAppActive_SuspendsOnForegroundBusy` passes.
  - Unit test `CustomPauseApp_ForcesSuspended_EvenWhenAutoPauseModeIsNever` passes.
- **Remaining Limitation:** Whitelisted apps (`CustomIgnoreApps`) must be configured by process name without `.exe` extension (case-insensitive).

---

### Item C: Dynamic Wallpaper Resumes when Desktop Becomes Available
- **Goal:** Returning to desktop, minimizing windows, or closing foreground apps must resume video playback from its current position without rewinding.
- **Source Files:**
  - `src/managed/Nova.Power/ForegroundAppDetector.cs`: Method `EvaluateCurrentStateWithProcess()`.
  - `src/managed/Nova.Agent/Program.cs`: Event handler `_foregroundDetector.ForegroundStateChanged`.
  - `src/native/nova-engine-video/src/engine_video.cpp`: Method `Resume()`.
- **Implementation Mechanism:**
  1. When desktop or taskbar becomes foreground, `ForegroundAppDetector` detects shell class (`Progman` or `WorkerW`).
  2. Sets `ForegroundBusy = false`.
  3. `PolicyEngine.Decide` restores profile to `Performance` or `Balanced`.
  4. `RendererSupervisor.ResumeSessionAsync()` dispatches IPC `Resume` command.
  5. In `engine_video.cpp`, `Resume()` sets `m_isPaused = false` and signals the wake event. Video playback continues from the existing Media Foundation sample timestamp.
- **Verification Evidence:**
  - Unit test `PolicyEngine_AutoPauseMode_WhenAppActive_PlaysWhenDesktopInForeground` passes.
- **Remaining Limitation:** System resume from low-power S3/S4 hardware sleep takes 1–2 seconds for GPU driver re-initialization.

---

### Item D: Downloads Page Displays Live Progress with Actual Byte Counts
- **Goal:** Progress must show actual downloaded megabytes, total file size, percentage, download speed (MB/s), and countdown ETA.
- **Source Files:**
  - `src/managed/Nova.Library/Services/DownloadManager.cs`: Class `DownloadItem`, property `ProgressDisplay`.
  - `src/managed/Nova.App/Views/DownloadsPage.xaml`: DataTemplate bindings for `ProgressDisplay` and `ProgressBar`.
- **Implementation Mechanism:**
  - `DownloadItem.ProgressDisplay` dynamically evaluates:
    ```csharp
    var receivedMb = BytesReceived / (1024.0 * 1024.0);
    var totalMb = TotalBytes.Value / (1024.0 * 1024.0);
    return $"{receivedMb:F1} MB / {totalMb:F1} MB ({ProgressPercentage:F0}%) • {SpeedDisplay} • {EtaDisplay}";
    ```
  - Speed is calculated using a rolling throughput window: `SpeedBytesPerSec`.
  - ETA is calculated as `(TotalBytes - BytesReceived) / SpeedBytesPerSec`.
  - UI updates are rate-limited to 180ms to avoid Dispatcher queue saturation.
- **Verification Evidence:**
  - Unit test `DownloadProgress_ReportsSpeedAndEtaAccurately` in `RealtimeDownloadProgressTests.cs` passes.
- **Remaining Limitation:** ETA display is hidden during the first 1.5 seconds of download while throughput rates stabilize.

---

### Item E: Downloads Must Not Appear Stuck or Show Fabricated Progress
- **Goal:** Indeterminate streams (chunked transfer without Content-Length) must indicate indeterminate state; failed downloads must report real network errors.
- **Source Files:**
  - `src/managed/Nova.Library/Services/DownloadManager.cs`: Property `IsIndeterminate`, method `DownloadFileAsync()`.
  - `src/managed/Nova.App/Views/DownloadsPage.xaml`: Binding `ProgressBar.IsIndeterminate="{x:Bind IsIndeterminate, Mode=OneWay}"`.
- **Implementation Mechanism:**
  - If server response lacks `Content-Length`, `TotalBytes = null` and `IsIndeterminate = true`.
  - `ProgressDisplay` reports actual received bytes: `"{receivedMb:F1} MB received • {SpeedDisplay}"`.
  - If network connection drops or server terminates stream, state transitions to `"failed"` with the actual exception message stored in `DownloadItem.ErrorMessage`.
- **Verification Evidence:**
  - Unit test `DownloadProgress_IndeterminateStream_ShowsReceivedBytes` passes.
- **Remaining Limitation:** Certain dynamic servers that stall TCP sockets without closing can trigger an HTTP timeout after 30 seconds.

---

### Item F: Home Must Not Contain Default/Demo Mock Content
- **Goal:** Fresh installations must present a clean, unseeded home page with clear action prompts rather than hardcoded mock wallpapers.
- **Source Files:**
  - `src/managed/Nova.Library/Database/WallpaperRepository.cs`: Method `InitializeDatabase()`.
  - `src/managed/Nova.App/ViewModels/HomeViewModel.cs`: Method `LoadData()`.
  - `src/managed/Nova.App/Views/HomePage.xaml`: Empty-state container.
- **Implementation Mechanism:**
  - `WallpaperRepository` database initialization script creates empty tables with zero pre-seeded sample records.
  - `HomeViewModel.LoadData()` queries `GetFeatured(10)`. If empty, `HasUserMedia = false`.
  - `HomePage.xaml` displays the empty state: *"Your wallpaper space starts here"* with 3 direct action buttons: "Import Video or Image", "Browse Built-in Browser", and "Open Wallpaper Studio".
- **Verification Evidence:**
  - Unit test `Catalog_IsCleanOnInitialize_NoSamplesSeeded` in `WallpaperRepositoryTests.cs` passes.
- **Remaining Limitation:** None. Fresh database contains exactly 0 records.

---

### Item G: Imported and Downloaded Media Must Persist in User's Library
- **Goal:** Media added via file picker or browser downloads must be recorded in SQLite and remain across app restarts.
- **Source Files:**
  - `src/managed/Nova.Library/Services/LibraryService.cs`: Method `ImportFileAsync()`.
  - `src/managed/Nova.Library/Database/WallpaperRepository.cs`: Method `Insert()`.
- **Implementation Mechanism:**
  - Computes SHA-256 hash of media file.
  - Generates thumbnail via Windows Imaging Component / Media Foundation frame extraction.
  - Inserts relational records into `wallpapers` and `wallpaper_files` within an ACID SQLite transaction.
  - Copies media file into `%LOCALAPPDATA%\NovaLive\Library\media\` if external, preserving storage paths.
- **Verification Evidence:**
  - Unit tests `ImportFileAsync_ValidVideo_CreatesDatabaseRecordAndThumbnail` and `CheckLibraryIntegrity_And_RelocateMissingFile` pass.
- **Remaining Limitation:** Moving media files outside NOVA requires running the Library Integrity Scan to update database paths.

---

### Item H: Downloaded Videos Eligible for Actual Wallpaper Application
- **Goal:** Downloaded videos must be directly selectable and applicable as desktop live wallpapers.
- **Source Files:**
  - `src/managed/Nova.App/ViewModels/DownloadsViewModel.cs`: Method `ApplyDownloadedAsync()`.
  - `src/managed/Nova.App/Services/WallpaperApplier.cs`: Method `ApplyAsync()`.
- **Implementation Mechanism:**
  - When download reaches `"completed"` state, user clicks "Set as Wallpaper".
  - `ApplyDownloadedAsync` imports the downloaded file into Library if not already indexed.
  - Passes the resulting `wallpaperId` to `IWallpaperApplier.ApplyAsync()`.
  - `WallpaperApplier` resolves media path, validates file existence, and dispatches `SetWallpaperMessage` over Named Pipes to `Nova.Agent`.
  - `Nova.Agent` starts `nova-renderer.exe` with `--hwnd <workerw> --media <path> --engine video`.
  - Confirms first frame presentation before reporting success.
- **Verification Evidence:**
  - End-to-end unit test `DownloadToDesktop_CompletedDownload_CanBeAppliedToDesktop` passes.
- **Remaining Limitation:** Downloaded videos must use supported formats (MP4, WebM) with hardware-decodable codecs.

---

### Item I: Error Notifications Must Never Look Like Success
- **Goal:** Failed operations must never show success InfoBars or green confirmation banners.
- **Source Files:**
  - `src/managed/Nova.App/ViewModels/HomeViewModel.cs`: Method `ApplyWallpaperAsync()`.
  - `src/managed/Nova.App/ViewModels/LibraryViewModel.cs`: Method `ApplyWallpaperAsync()`.
  - `src/managed/Nova.App/ViewModels/DownloadsViewModel.cs`: Method `ApplyDownloadedAsync()`.
  - `src/managed/Nova.Agent/Program.cs`: First frame presentation confirmation handshake.
- **Implementation Mechanism:**
  - `IWallpaperApplier.ApplyAsync()` returns `Result<bool>`.
  - If `Result.IsFailure`:
    - `StatusSeverity = InfoBarSeverity.Error;`
    - `StatusMessage = $"[{res.Error.Code}] {res.Error.Message}";`
    - Applied wallpaper model is NOT updated; session status remains "Idle".
  - If `Nova.Agent` fails to receive `FIRST_FRAME_PRESENTED` from `nova-renderer` within 8 seconds, it aborts the session and returns `false` to the App client.
- **Verification Evidence:**
  - Unit test `WallpaperApplyTests.FailedRenderer_ReportsError` passes.
  - Code audit confirms no code path sets `InfoBarSeverity.Success` on error.
- **Remaining Limitation:** None. Error propagation is strictly typed via `Result<T>`.

---

## 3. Summary of Verification State

All nine user requirements are supported by implemented, active, test-verified source code in the repository.
