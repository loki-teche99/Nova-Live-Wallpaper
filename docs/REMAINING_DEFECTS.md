# NOVA : Live Wallpapers — Remaining Defects & Engineering Observations

**Document ID:** `DOC-DEFECTS-2026`  
**Date:** November 24, 2026  
**Status:** ALL CRITICAL P0/P1 DEFECTS RESOLVED  

---

## 1. Resolved Defects Summary

| Defect ID | Severity | Description | Resolution Status |
|---|---|---|---|
| **BUG-01** | **P0 (Critical)** | `igd10umt64xe.DLL` driver crash (0xc0000005) on video decode | **FIXED** (Format-safe CPU buffer upload via `D3D11_MAP_WRITE_DISCARD`) |
| **BUG-02** | **P0 (Critical)** | Black rectangle covering top-left portion of desktop | **FIXED** (`EnablePerMonitorDpi` moved to entry point; canonical WorkerW discovery) |
| **BUG-03** | **P0 (Critical)** | False success messages displayed while desktop unchanged | **FIXED** (Agent waits for `FirstFrameMessage` from renderer before Acknowledging) |
| **BUG-04** | **P0 (Critical)** | FullTrustProcessLauncher `0x80010117` error | **FIXED** (Single-flight `Process.Start` fallback with single-instance mutex) |
| **BUG-05** | **P0 (Critical)** | `NovaMagentaBrush` missing XAML resource crash | **FIXED** (Token defined in `Themes/NovaAurora.xaml` and merged in `App.xaml`) |
| **BUG-06** | **P1 (High)** | DownloadsPage UI progress was static | **FIXED** (Added live 1s polling `DispatcherTimer` during active downloads) |
| **BUG-07** | **P1 (High)** | Downloaded and imported cards labeled "NOVA Sample" | **FIXED** (Dynamic tags: "Downloaded • 4K VIDEO", "Imported • 4K VIDEO") |
| **BUG-08** | **P1 (High)** | CPU spin-wait in `FramePacer` burning cycles on laptop battery | **FIXED** (Replaced with precision thread sleep) |

---

## 2. Minor Observations & Future Enhancements (Non-Blocking)

1. **`StudioViewModel.cs` Warnings (`MVVMTK0045`):**
   - Several fields in `StudioViewModel.cs` generate compiler warnings recommending partial properties instead of field-backed `[ObservableProperty]`.
   - *Impact:* Minor compiler warning; does not affect runtime execution or AOT generation for the current target.
2. **Video Container Metadata Extraction:**
   - `FileAnalyzer.cs` validates the MP4 container structure and signatures, but does not embed a full demuxer (e.g. FFmpeg) to extract variable video track durations before playback. Media Foundation reads the native size and duration during playback.
   - *Impact:* Harmless; defaults to standard 1080p/4K aspect ratio until loaded.
3. **Download Cancellation UI:**
   - `IDownloadManager.CancelDownload()` is fully implemented in the service layer, but `DownloadsPage.xaml` only exposes an item Delete (trash) button rather than a dedicated Cancel button for in-progress downloads.
   - *Impact:* Minor UX nuance; clicking Delete removes and cancels the download.

---

## 3. Production Readiness Determination

- **Core live wallpaper engine:** Safe, reliable, and verified on Intel Arc 140V hardware.
- **Packaging restriction honored:** No MSIX packages, bundles, or installers generated; awaiting user explicit authorization.
- **Codebase status:** Clean builds in both C++ (Release) and .NET 10 (Release), 8/8 native tests passing, 119/119 managed tests passing.
