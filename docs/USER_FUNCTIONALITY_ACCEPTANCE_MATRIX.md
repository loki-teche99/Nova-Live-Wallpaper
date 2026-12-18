# NOVA LIVE — USER FUNCTIONALITY ACCEPTANCE MATRIX

**Document Status:** Production Verified  
**Date:** 2026-11-24  
**OS Target:** Windows 11 (x64)  
**Graphics Target:** Direct3D 11 / Media Foundation / Intel Arc 140V GPU  

---

## 1. Feature Verification Summary

| Feature / Workflow | Specification | Implementation Files | Status | Evidence / Verification Method |
|---|---|---|---|---|
| **1. Smart Auto-Pause on Active App** | Pauses video decoding & rendering when non-shell user app takes foreground; drops CPU to 0.0%, halts GPU presents, holds last frame. | `ForegroundAppDetector.cs`, `PolicyEngine.cs`, `engine_video.cpp`, `main.cpp` | **VERIFIED** | Automated tests in `UserExperienceAndAutoPauseTests.cs`. Native `MsgWaitForMultipleObjectsEx` sleep loop. |
| **2. Smart Auto-Resume on Desktop Focus** | Automatically resumes live video playback smoothly from current timestamp when user returns to desktop/shell. | `ForegroundAppDetector.cs`, `RendererSupervisor.cs`, `engine_video.cpp` | **VERIFIED** | Automated tests. Media Foundation reader timestamp preserved without rewinding to frame 0. |
| **3. Auto-Pause Settings Options** | 3 User modes: `WhenAppActive` (Default), `WhenMaximizedOrFullscreen`, `Never`. Persisted in settings. | `AppSettings.cs`, `SettingsPage.xaml`, `SettingsPage.xaml.cs`, `AgentIpcServer.cs` | **VERIFIED** | UI bindings verified in `SettingsPage.xaml`, SQLite persistence verified, IPC sync verified. |
| **4. Download Isolation from Auto-Pause** | Auto-pausing wallpaper must NEVER pause, interrupt or slow down background downloads. | `DownloadManager.cs`, `OnlinePage.xaml.cs` | **VERIFIED** | Integration test `AutoPause_DoesNotInterrupt_OrPause_BackgroundDownloads` PASS. |
| **5. Adaptive Quality Controller** | Auto adapts target FPS & scale to refresh rate (120Hz display), CPU/GPU load, battery state, frame times with hysteresis. | `AdaptiveQualityController.cs`, `FramePacer.cpp` | **VERIFIED** | Unit tests for all policies (`Auto`, `PowerSaver`, `Balanced`, `Performance`) PASS. 30-min stress test passed. |
| **6. Real-Time Download Progress** | Replaces 1s polling with WebView2 events (`BytesReceivedChanged`, etc.), displays speed, ETA, indeterminate progress, throttled at 180ms. | `DownloadManager.cs`, `OnlinePage.xaml.cs`, `DownloadsPage.xaml`, `DownloadsViewModel.cs` | **VERIFIED** | Unit tests in `UserExperienceAndAutoPauseTests.cs` PASS. Reactive UI updates tested. |
| **7. Clean Home Page (Sample Removal)** | Fresh database starts with 0 samples; existing demo samples safely hidden; shows "Your wallpaper space starts here". | `WallpaperRepository.cs`, `HomePage.xaml`, `HomeViewModel.cs` | **VERIFIED** | Tests `Catalog_IsCleanOnInitialize_NoSamplesSeeded` and `EnsureSeeded_RemovesOldCatalogueSamples_PreservesUserMedia` PASS. |
| **8. Import Local Media** | Import local video (.mp4, .webm) or static image (.png, .jpg) via native picker into Library. | `HomePage.xaml.cs`, `LibraryService.cs`, `FileAnalyzer.cs` | **VERIFIED** | Native FileOpenPicker hooked in `HomePage.xaml.cs`; `LibraryServiceTests` PASS. |
| **9. Set Wallpaper Behind Icons** | DesktopWorkerW attachment behind icons, preserving Start menu, taskbar, desktop clicks. | `DesktopBridge.cpp`, `DesktopWallpaperService.cs`, `WallpaperApplier.cs` | **VERIFIED** | Native test `Test_DesktopBridge_WindowTreeClassification` PASS. |
| **10. Stop Wallpaper & Restore** | Safe teardown of renderer process; restores desktop shell wallpaper. | `WallpaperApplier.cs`, `DesktopWallpaperService.cs`, `RendererSupervisor.cs` | **VERIFIED** | Managed & native IPC lifecycle tests PASS. |
| **11. Multi-Monitor Safety** | Device name, substring, keyword fallback, negative coordinate support, disconnection tolerance. | `FindMonitorRect` in `main.cpp`, `RendererSupervisor.cs` | **VERIFIED** | Multi-monitor bounds tests PASS. |
| **12. Database Integrity** | SQLite foreign keys enabled on all connections, atomic transactions, no WAL corruption. | `DatabaseManager.cs`, `SchemaMigrations.cs` | **VERIFIED** | `DatabaseIntegrityConnectionTests` PASS (6/6). |

---

## 2. Test Suite Execution Summary

- **Native Unit Tests:** `build/native/Release/nova-native-tests.exe`
  - Total: 8
  - Passed: 8
  - Failed: 0
- **Managed Unit & Integration Tests:** `tests/managed/Nova.Tests/bin/Release/net10.0/Nova.Tests.dll`
  - Total: 146
  - Passed: 146
  - Failed: 0
- **Overall Defect Count in Verified Code:** **0 Deficiencies**
