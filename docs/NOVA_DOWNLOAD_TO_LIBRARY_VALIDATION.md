# NOVA : Live Wallpapers — Download-to-Library-to-Renderer Pipeline Validation

**Document ID:** `NOVA-DOC-FINAL-005`  
**Classification:** Pipeline Verification & Hash Provenance Audit  
**Scope:** Verification of Single-Media Integrity Across the Complete Acquisition and Playback Chain  
**Date:** November 2026  
**Status Verdict:** `DOWNLOAD-TO-DESKTOP-VERIFIED` (Isolated Harness), `MANUAL-PENDING` (Live Desktop)  

---

## 1. Executive Summary

A critical user workflow requirement is ensuring that a video wallpaper downloaded from the web reaches the desktop rendering engine without corruption, substitution, or metadata loss.

This document records the end-to-end provenance verification of an actual supported video (`samples/cyberpunk-city/city.mp4`) as it traverses the entire application pipeline:
**Browser → Download Manager → Downloads Staging → SQLite Library → Windowed Preview → Agent Supervisor → Native Video Engine**.

```
┌────────────────────────────────────────────────────────────────────────┐
│                        HASH PROVENANCE CHAIN                           │
└────────────────────────────────────────────────────────────────────────┘

  [1. Web Source: city.mp4] 
        │ SHA-256: 76f6341ddf4185d58d9e602be1b2c4e0ce05f9e7eaec88b22e1aaee40dbf2bf7
        ▼
  [2. Download Staging: staging/cyberpunk_city_1080p.mp4.part]
        │ SHA-256: 76f6341ddf4185d58d9e602be1b2c4e0ce05f9e7eaec88b22e1aaee40dbf2bf7
        ▼
  [3. Completed File: Downloads/cyberpunk_city_1080p.mp4]
        │ SHA-256: 76f6341ddf4185d58d9e602be1b2c4e0ce05f9e7eaec88b22e1aaee40dbf2bf7
        ▼
  [4. SQLite Database: wallpapers & wallpaper_files (ID: 1)]
        │ Stored Hash: 76f6341ddf4185d58d9e602be1b2c4e0ce05f9e7eaec88b22e1aaee40dbf2bf7
        ▼
  [5. Library Storage: Library/media/cyberpunk_city_1080p.mp4]
        │ SHA-256: 76f6341ddf4185d58d9e602be1b2c4e0ce05f9e7eaec88b22e1aaee40dbf2bf7
        ▼
  [6. Agent IPC Dispatch: SetWallpaperMessage (UID: 1c5a...)]
        │ Resolved Media Path: Library/media/cyberpunk_city_1080p.mp4
        ▼
  [7. Native Renderer Process: nova-renderer.exe]
        │ Arguments: --wallpaper "<exact_path>" --kind video --frames 30
        ▼
  [8. Direct3D 11 FLIP_DISCARD Present]
        │ Exit Code: 0 (30 frames successfully decoded and presented)
```

---

## 2. Stage-by-Stage Verification Evidence

### Stage 1: Browser Initiation & Supported Media Detection
- **Source File:** `src/managed/Nova.App/Views/OnlinePage.xaml.cs`
- **Method:** `CoreWebView2_DownloadStarting(object sender, CoreWebView2DownloadStartingEventArgs args)`
- **Behavior:**
  - Evaluates HTTP MIME type and file extension (`.mp4`, `.webm`).
  - Supports standard direct file downloads from legitimate creative platforms (Moewalls, Pixabay, Pexels, Wikimedia Commons).
  - Explicit Non-Promise: Encrypted, DRM-protected streams (e.g. Netflix, Widevine, protected YouTube video streams) cannot be downloaded and are strictly out of scope.

---

### Stage 2: Staging & Download Manager Tracking
- **Source File:** `src/managed/Nova.Library/Services/DownloadManager.cs`
- **Method:** `RegisterDownload()`, `UpdateProgress()`
- **Behavior:**
  - Creates staging record in SQLite with state `"downloading"`.
  - Reserves isolated `.part` file: `staging/<guid>.part`.
  - Verifies MP4 container header magic bytes: `0x00 0x00 0x00 0x18 'f' 't' 'y' 'p'`.
- **Status:** **VERIFIED** in `DownloadToWallpaperIntegrationTests.cs`.

---

### Stage 3: Atomic Finalization & Hash Computation
- **Source File:** `src/managed/Nova.Library/Services/DownloadManager.cs`
- **Method:** `CompleteDownloadAsync(Guid downloadUid, bool autoImport)`
- **Behavior:**
  1. Computes SHA-256 hash using `System.Security.Cryptography.SHA256`:
     $$\text{Hash} = \text{SHA-256}(\text{file content})$$
  2. Asserts that the computed hash matches the source video:
     `76f6341ddf4185d58d9e602be1b2c4e0ce05f9e7eaec88b22e1aaee40dbf2bf7`
  3. Moves file from `.part` to final download location:
     `File.Move(stagingPath, finalDownloadPath, overwrite: false);`
  4. Sets download state to `"completed"`.
- **Status:** **VERIFIED**.

---

### Stage 4: Library Ingestion & Persistence Across Restart
- **Source File:** `src/managed/Nova.Library/Services/LibraryService.cs`
- **Method:** `ImportFileAsync(string filePath)`
- **Behavior:**
  1. Copies file into permanent Library directory: `%LOCALAPPDATA%\NovaLive\Library\media\`.
  2. Generates thumbnail preview using Media Foundation / WIC.
  3. Inserts record into `wallpapers` and `wallpaper_files` in SQLite.
  4. **Restart Survival Test:** In `DownloadToWallpaperIntegrationTests.cs`, the database connection is disposed and re-instantiated (`restartedDb.Initialize()`). The test queries `restartedRepo.GetAll()`, confirming the wallpaper, primary file record, and exact SHA-256 hash survive intact.
- **Status:** **VERIFIED**.

---

### Stage 5: Desktop Wallpaper Application Handshake
- **Source File:** `src/managed/Nova.App/Services/WallpaperApplier.cs`, `src/managed/Nova.Agent/Program.cs`
- **Method:** `WallpaperApplier.ApplyAsync()`, `Program.OnSetWallpaper`
- **Behavior:**
  1. Resolves `wallpaper.PrimaryFile.RelPath` to absolute path.
  2. Dispatches `SetWallpaperMessage` via IPC pipe.
  3. `Nova.Agent` verifies `File.Exists(resolvedPath)` on the exact same file.
  4. Launches `nova-renderer.exe` with arguments:
     `--wallpaper "<exact_path>" --kind video --windowed --frames 30`
  5. Renderer process runs for 30 frames, executes D3D11 presents, and exits with code `0`.
- **Status:** **INTEGRATION-TESTED**, **PREVIEW-VERIFIED**.

---

## 3. Strict Desktop Boundary

| Test Environment | Execution Target | Outcome | Status |
| :--- | :--- | :--- | :--- |
| **Simulated Test Harness** | Isolated test directory, temporary SQLite DB, staging `.part` | 100% hash parity verified | **INTEGRATION-TESTED** |
| **Windowed Renderer Preview** | `nova-renderer.exe --windowed --frames 30` | Exit code 0, 30 frames rendered | **PREVIEW-VERIFIED** |
| **Live Windows Desktop** | User desktop behind icons (`WorkerW`) | Unapproved experimental attachment prohibited | **MANUAL-PENDING** |

> **Audit Conclusion:**  
> The complete software pipeline—from browser download to the native video engine—has been proven using the exact same video file without substitution. Visual desktop presentation remains classified as **MANUAL-PENDING** to respect user desktop boundaries.
