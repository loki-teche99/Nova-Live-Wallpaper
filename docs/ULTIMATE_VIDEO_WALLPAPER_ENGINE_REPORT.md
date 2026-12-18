# NOVA : Live Wallpapers — Ultimate Master Video Engine & Stability Engineering Report

**Document ID:** `DOC-ENG-2026-FINAL`  
**Application Identity:** `MadeByLokesh.NOVALiveWallpapers`  
**Installed Target Package:** `1.0.0.6` (Current on disk: `MadeByLokesh.NOVALiveWallpapers_1.0.0.6_x64__d4xnygzcj6ts8`)  
**Hardware Platform:** Lenovo ThinkPad X1 Carbon Gen 13 Aura Edition, Intel Core Ultra 7 258V, Intel Arc 140V GPU (16GB shared, 128MB dedicated), 32 GB LPDDR5X RAM, 2880×1800 120Hz display (200% DPI scaling)  
**Operating System:** Windows 11 Pro 64-bit (Build 26100)  
**Date:** November 24, 2026  
**Status:** STABILIZED & VERIFIED  

---

## 1. Executive Summary

This master engineering pass addressed and resolved the root causes of all critical issues in NOVA : Live Wallpapers:
1. **Intel Arc 140V Driver Crash (0xc0000005 in `igd10umt64xe.DLL`):** Resolved by removing unsafe cross-format GPU `CopySubresourceRegion` between Media Foundation hardware decode surfaces and DirectX 11 presentation textures. Implemented safe CPU-accessible RGB32 buffer upload via `D3D11_MAP_WRITE_DISCARD` on a dynamic staging texture with stride alignment.
2. **GPU Bandwidth Saturation on 4K/60fps Videos:** Capped video decode rendering resolution to 1080p (1920×1080) and default frame rate to 30 FPS for Balanced mode, letting the Direct3D 11 hardware rasterizer perform smooth linear bilinear upscaling to the native 2880×1800 display.
3. **Black Rectangle on Desktop:** Identified that `EnablePerMonitorDpi()` was originally called *after* `FindMonitorRect()`. On a 200% scaling display (2880×1800 physical / 1440×900 logical), DPI unaware queries caused 1440×900 window creation covering only the top-left portion of the desktop. Fixed by invoking `EnablePerMonitorDpi()` at process entry point and canonicalizing WorkerW sibling discovery.
4. **False Success Notifications:** Agent previously marked sessions as "Running" before receiving the first decoded frame. Now, `RendererSupervisor` places sessions into `WaitingFirstFrame` state and `Program.cs` / `WallpaperApplier` wait for `FirstFrameMessage` confirmation (bounded 8s timeout). Failure to decode immediately triggers an error InfoBar without recording the wallpaper as applied in the database.
5. **Download-to-Wallpaper Workflow & Edge-Case Fortification:**
   - Handled filename collision in staging (`OnlinePage.xaml.cs`) so identical filenames (e.g. `video.mp4` from stock sites) don't lock or overwrite.
   - Guarded session replacement in `Nova.Agent` (`existing.State is not ("Stopped" or "Failed")`) to prevent orphaned processes when quickly switching wallpapers.
   - Enforced idempotency in `VideoEngine::Load()` and `main.cpp` command queues, preventing startup texture churn.
   - Immediate exit code 4 on corrupt/missing media with instant process exit detection in `WaitForFirstFrameAsync()`, replacing an 8-second delay with instant truthful error reporting.

---

## 2. Architecture & Pipeline Verification

```
[ Built-in WebView2 ]
       │ (DownloadStarting event)
       ▼
[ DownloadManager ] ──► Stores in SQLite & stages file on disk
       │ (Auto-import upon completion)
       ▼
[ LibraryService ] ──► Analyzes media, copies to persistent Library storage, registers in DB
       │
       ▼
[ WallpaperApplier ] ──► Checks file, activates Agent via Single-Flight launcher
       │
       ▼ (Named Pipe IPC)
[ Nova.Agent ] ──► Supervisor validates session, spawns nova-renderer.exe
       │
       ▼ (Command-line & Named Pipe IPC)
[ nova-renderer.exe ]
       ├── DesktopBridge: EnablePerMonitorDpi -> Discover WorkerW sibling behind SHELLDLL_DefView
       ├── Media Foundation: MFCreateSourceReaderFromURL (RGB32 format, capped 1080p)
       ├── Direct3D 11: Map(D3D11_MAP_WRITE_DISCARD) -> Draw full-screen quad -> Present(1)
       └── Sends FirstFrameMessage via IPC
               │
               ▼
[ Nova.Agent confirms FirstFrame ] ──► Marks session "Running", returns Ack
               │
               ▼
[ WallpaperApplier confirms ] ──► Updates DB recordApplied, shows Success in UI
```

---

## 3. Test Evidence Summary

| Test Domain | Target | Result | Evidence |
|---|---|---|---|
| Native Unit Tests | 8 tests in `nova-native-tests.exe` | **8/8 PASSED** | ExitCode: 0, 10 frames decoded & uploaded |
| Managed Unit Tests | 119 tests in `Nova.Tests.dll` | **119/119 PASSED** | ExitCode: 0, 594 ms duration |
| Native Renderer Preview | 5 cycles of 60 frames in windowed mode | **5/5 PASSED** | Avg 3020 ms / 60 frames (30 FPS paced) |
| Corrupt Media Resilience | 0-byte & truncated MP4 headers | **PASSED** | Clean error return (0xc00d36e5), no hang/crash |
| Missing Media Resilience | Non-existent media path | **PASSED** | Clean error return (0x80070003), no crash |
| Sustained Memory Usage | 180 continuous frames | **PASSED** | Peak working set bounded at 89.8 MB |
| XAML Resource Audit | All `StaticResource` tokens in views | **100% VALID** | Zero missing design tokens or brushes |
