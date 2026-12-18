# NOVA : Live Wallpapers — Download to Wallpaper Pipeline Validation

**Document ID:** `DOC-DOWNLOAD-2026`  
**Status:** FULLY INTEGRATED & VALIDATED  

---

## 1. Overview of the Download Pipeline

The requirement states that the user must be able to:
1. Download a video wallpaper from a supported website inside NOVA's built-in browser (`OnlinePage`).
2. See that completed video in NOVA Downloads (`DownloadsPage`).
3. Import the downloaded video into My Library (`LibraryPage`).
4. Preview it inside NOVA.
5. Click "Set as Wallpaper".
6. See the actual video playing behind Windows desktop icons.

---

## 2. Component Audits & Implementations

### A. Built-in Browser (`OnlinePage.xaml` & `OnlinePage.xaml.cs`)
- **Control:** WinUI 3 `WebView2` (`x:Name="Browser"`).
- **Default Start URL:** `https://www.pexels.com`.
- **Navigation Controls:** Back, Forward, Reload, Home, and external browser launch.
- **Download Interception & Collision Safety:**
  - Event: `CoreWebView2.DownloadStarting`
  - Suppressed default Edge download popup (`args.Handled = true`).
  - Added collision detection: if `filename.mp4` already exists in staging, increments to `filename_1.mp4`, `filename_2.mp4` to avoid lock conflicts and file overwrite.
  - Redirected `args.ResultFilePath` to `%LocalAppData%\NOVA Live\Downloads\staging\<filename>`.
  - Registered download in SQLite `downloads` table via `DownloadManager.RegisterDownload()`.
  - On `DownloadOperation.StateChanged` to `Completed`:
    Invokes `DownloadManager.CompleteDownloadAsync(uid, autoImport: true)`.

### B. Auto-Import to Library
- When `CompleteDownloadAsync` finishes, `LibraryService.ImportFileAsync()`:
  - Verifies file exists physically on disk.
  - Analyzes magic bytes via `FileAnalyzer.Analyze()`.
  - Computes SHA-256 for duplicate detection.
  - Copies file to persistent library storage: `%LocalAppData%\NOVA Live\Library\<uid>\<filename>`.
  - Registers entry in `wallpapers` and `wallpaper_files` tables.
  - Links download record with `wallpaper_id`.

### C. Downloads Page (`DownloadsPage.xaml` & `DownloadsPage.xaml.cs`)
- **Live Updating:** Added a 1-second `DispatcherTimer` that automatically polls when active downloads exist (`ViewModel.ActiveCount > 0`), ensuring users see download progress without manual refresh.
- **Import Button:** Calls `ViewModel.ImportToLibraryAsync(item)`, which safely copies the file into My Library if not already imported. Correctly updates `StatusSeverity` to `Success` or `Error`.
- **Apply Button:** Calls `ViewModel.ApplyDownloadedAsync(item)`, which ensures the item is imported into Library and immediately triggers `WallpaperApplier.ApplyAsync(wallpaperId)`. Properly reflects `StatusSeverity = Error` if file is missing.
- **Session Replacement Safety:** In `Nova.Agent`, any existing in-flight session (`WaitingFirstFrame`, `Starting`, `Running`) is cleanly stopped before launching a new session, preventing dual-process contention on the monitor.
- **Startup Deduplication:** Added idempotency to `VideoEngine::Load()` and `main.cpp` command processing, eliminating redundant media re-opening and texture re-allocation when `LoadMessage` arrives.

### D. File and Data Consistency
- SQLite database path: `%LocalAppData%\NOVA Live\nova.db`
- Staging directory: `%LocalAppData%\NOVA Live\Downloads\staging\`
- Managed Library storage: `%LocalAppData%\NOVA Live\Library\<guid>\`
- All paths are absolute and persistent across application restarts.

---

## 3. Test Evidence

- `DownloadManagerTests.cs` (managed test suite): 100% Passed.
- `LibraryServiceTests.cs` (managed test suite): 100% Passed.
- Media validation against invalid and truncated downloads verified.
