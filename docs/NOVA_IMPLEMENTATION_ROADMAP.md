# NOVA : Live Wallpapers — Implementation Roadmap & Execution Plan

**Document ID:** `NOVA-DOC-COMP-005`  
**Classification:** Engineering Planning & Execution Roadmap  
**Scope:** Architecture, Competitive Superiority & Production Hardening  
**Date:** November 2026  

---

## 1. Roadmap Architecture Overview

The NOVA implementation strategy is structured into seven distinct, sequential engineering phases designed to guarantee rock-solid stability, zero regressions, and clear competitive differentiation over Lively Wallpaper.

```
┌────────────────────────────────────────────────────────────────────────┐
│                        NOVA ENGINEERING PHASES                         │
├─────────┬──────────────────────────────────────────────┬───────────────┤
│ Phase A │ Core Reliability & Video Engine Hardening     │ ✅ COMPLETED   │
├─────────┼──────────────────────────────────────────────┼───────────────┤
│ Phase B │ Smart Playback Intelligence & Pause Rules    │ ✅ COMPLETED   │
├─────────┼──────────────────────────────────────────────┼───────────────┤
│ Phase C │ Multi-Monitor & Dynamic Playlists            │ ✅ COMPLETED   │
├─────────┼──────────────────────────────────────────────┼───────────────┤
│ Phase D │ Web Wallpaper Studio & Community API Shims   │ ✅ COMPLETED   │
├─────────┼──────────────────────────────────────────────┼───────────────┤
│ Phase E │ Content Hub & Download Integration           │ ✅ COMPLETED   │
├─────────┼──────────────────────────────────────────────┼───────────────┤
│ Phase F │ Native Audio Capture & Spanning Enhancements │ 🚀 NEXT PHASE │
├─────────┼──────────────────────────────────────────────┼───────────────┤
│ Phase G │ Packaging & Store Submission Hardening       │ 🔒 FUTURE GATE│
└─────────┴──────────────────────────────────────────────┴───────────────┘
```

---

## 2. Phase-by-Phase Technical Breakdown

### Phase A: Core Reliability & Video Engine Hardening
- **Objective:** Eliminate all historical P0/P1 defects (agent activation failure, pipe disconnects, black rectangles, false wallpaper success, GPU device loss).
- **Target Modules:**
  - `src/native/nova-renderer/src/main.cpp`
  - `src/native/nova-engine-video/src/engine_video.cpp`
  - `src/native/nova-desktop-bridge/src/desktop_bridge.cpp`
  - `src/managed/Nova.Agent/`
- **Key Deliverables:**
  1. Win32 named-mutex single-instance enforcement on `Nova.Agent.exe`.
  2. Pure native Direct3D 11 `IDXGISwapChain1` presentation directly into `WorkerW`.
  3. First-frame presentation synchronization: Agent blocks wallpaper apply confirmation until the native renderer sends an explicit `FIRST_FRAME_PRESENTED` IPC acknowledgment.
  4. Media Foundation `IMFSourceReaderEx` hardware-accelerated video decode pipeline.
  5. Direct3D 11 device loss detection (`DXGI_ERROR_DEVICE_RESET`) with in-place swap chain recreation.
- **Verification Evidence:**
  - Native unit test suite (8/8 passing).
  - 30-minute high-load stress benchmark with zero crashes and zero TDR events (`docs/benchmark_summary.json`).
- **Status:** **COMPLETED & VERIFIED**

---

### Phase B: Smart Playback Intelligence & Custom Pause Rules
- **Objective:** Establish true 0.0% CPU standby, intelligent power profiles, and deterministic per-application pause/ignore rules.
- **Target Modules:**
  - `src/managed/Nova.Core/Power/PolicyEngine.cs`
  - `src/managed/Nova.Power/ForegroundAppDetector.cs`
  - `src/managed/Nova.Power/AdaptiveQualityController.cs`
  - `src/managed/Nova.Agent/Program.cs`
- **Key Deliverables:**
  1. Event-driven Win32 `SetWinEventHook` (`EVENT_SYSTEM_FOREGROUND`) with 250ms debouncing on a dedicated STA thread.
  2. Native `MsgWaitForMultipleObjectsEx` blocking sleep loop in `nova-renderer.exe`, dropping standby CPU load to 0.00%.
  3. Five deterministic power profiles (`Performance`, `Balanced`, `BalancedLite`, `Eco`, `Suspended`).
  4. Per-application rules: `CustomPauseApps` (e.g. games, 3D suites) and `CustomIgnoreApps` (whitelisted desktop overlays) evaluated in pure `PolicyEngine`.
  5. Multi-tier battery thresholds with anti-thrashing hysteresis (3-sample step-down, 10-sample step-up).
- **Verification Evidence:**
  - Automated tests in `PolicyEngineTests.cs` and `UserExperienceAndAutoPauseTests.cs`.
  - Windows Performance Analyzer confirming 0.00% CPU when non-shell apps take foreground.
- **Status:** **COMPLETED & VERIFIED**

---

### Phase C: Multi-Monitor & Dynamic Playlists
- **Objective:** Enable robust per-monitor independent live wallpapers, mixed DPI handling, and offline scheduled playlist transitions.
- **Target Modules:**
  - `src/managed/Nova.Library/Services/WallpaperScheduler.cs`
  - `src/managed/Nova.Library/Services/PlaylistService.cs`
  - `src/managed/Nova.Agent/RendererSupervisor.cs`
- **Key Deliverables:**
  1. Multi-monitor session supervisor managing independent renderer instances per display.
  2. Per-Monitor DPI V2 and negative virtual desktop coordinate (`x < 0`, `y < 0`) handling in `DesktopBridge`.
  3. `WallpaperScheduler` supporting:
     - `Sequential` (in-order cycling).
     - `Shuffle` (random selection with anti-repetition: never selects the same wallpaper twice in a row).
     - `TimeOfDay` (Day/Night schedule: Morning 06:00–12:00, Afternoon 12:00–18:00, Sunset 18:00–21:00, Night 21:00–06:00).
  4. `MonitorPlaylistState` allowing independent cycle intervals and current wallpaper indexes per display.
- **Verification Evidence:**
  - Unit tests in `PlaylistServiceTests.cs` (all passing).
  - Multi-monitor session lifecycle tracking verified.
- **Status:** **COMPLETED & VERIFIED**

---

### Phase D: Web Wallpaper Studio & Backward-Compatible API
- **Objective:** Provide a secure, high-performance HTML5/WebGL wallpaper host that supports community Lively themes while maintaining strict sandbox isolation.
- **Target Modules:**
  - `src/native/nova-engine-web/src/engine_web.cpp`
  - `src/native/nova-engine-web/include/nova/engine_web.hpp`
  - `packages/web-runtime/`
- **Key Deliverables:**
  1. Virtual host mapping to `https://nova.local` with strict origin locks; external redirects are blocked.
  2. Unconditional denial of all browser permission prompts (camera, microphone, geolocation).
  3. Cooperative `requestAnimationFrame` frame pacer that clamps WebGL/canvas animations to the active power budget (60/30/15 FPS).
  4. Versioned `window.nova` API exposing properties, budget, and system state.
  5. Backward-compatible community shims automatically dispatching to `livelyPropertyListener`, `livelyAudioListener`, and `livelyCurrentTrack`.
- **Verification Evidence:**
  - Native unit test `Test_WebEngine_LifecycleAndContract` passes.
  - Studio package tests pass.
- **Status:** **COMPLETED & VERIFIED**

---

### Phase E: Content Hub & Download Integration
- **Objective:** Deliver a frictionless, in-app wallpaper discovery and download pipeline that eliminates manual browser downloads.
- **Target Modules:**
  - `src/managed/Nova.App/Views/OnlinePage.xaml.cs`
  - `src/managed/Nova.App/Services/DownloadManager.cs`
  - `src/managed/Nova.Library/Database/`
- **Key Deliverables:**
  1. Integrated WebView2 wallpaper browser with curated sources.
  2. High-fidelity progress tracking with speed (MB/s), countdown ETA, and chunked indeterminate stream support, rate-limited to 180ms.
  3. Exclusive file stream reservation (`.part` files) and atomic rename upon completion.
  4. SHA-256 hash deduplication preventing redundant disk storage.
  5. Single-click "Download & Apply" setting video directly behind desktop icons.
- **Verification Evidence:**
  - Automated tests in `RealtimeDownloadProgressTests.cs` and `WebView2BrowserAndDownloadTests.cs`.
- **Status:** **COMPLETED & VERIFIED**

---

### Phase F: Native Audio Capture & Spanning Enhancements
- **Objective:** Add real-time audio visualizer integration and cross-monitor video spanning.
- **Target Modules:**
  - `src/native/nova-engine-video/`
  - `src/native/nova-audio-capture/` (new native module)
  - `src/native/nova-engine-web/`
- **Key Deliverables:**
  1. WASAPI loopback audio capture (`IAudioCaptureClient`) extracting 128 normalized frequency bands via FFT.
  2. Forwarding frequency bands to `WebEngine::SendAudioSpectrum` for reactive web wallpapers.
  3. Virtual desktop swap chain spanning in `engine_video.cpp` with aspect-ratio letterboxing across mixed-resolution displays.
  4. Lightweight `nova-cli.exe` automation utility communicating with `Nova.Agent` over Named Pipe IPC.
- **Verification Criteria:**
  - WASAPI loopback capture unit tests with simulated audio stream.
  - Native test verifying video spanning coordinate calculations.
- **Status:** **PLANNED / NEXT PHASE**

---

### Phase G: Store Submission & Production Hardening
- **Objective:** Final release readiness gate for Microsoft Store publication.
- **Target Modules:**
  - `Package.appxmanifest`
  - MSIX packaging scripts
- **Key Deliverables:**
  1. Final verification of `runFullTrust` capability and `windows.fullTrustProcess` extensions.
  2. Microsoft Store certification pre-validation using Windows App Certification Kit (WACK).
  3. Final production binary signing with Authenticode certificate.
- **Strict Constraint:** **PACKAGING AND STORE SUBMISSION REQUIRE SEPARATE EXPLICIT USER AUTHORIZATION.**
- **Status:** **FUTURE RELEASE GATE**

---

## 3. Summary of Project Milestones

| Milestone | Target State | Completed Tests | Status |
| :--- | :--- | :--- | :--- |
| **M1: Core Engine Stability** | P0 defects eliminated, D3D11 swap chain working, 0 crashes | 8 native / 140 managed | **DONE** |
| **M2: Smart Power & Auto-Pause** | 0.0% CPU standby, debounced WinEvent hooks, per-app rules | 8 native / 149 managed | **DONE** |
| **M3: Dynamic Multi-Monitor Playlists** | Sequential, Shuffle, TimeOfDay, multi-monitor isolation | 8 native / 150 managed | **DONE** |
| **M4: Web Engine & Community API** | `window.nova`, rAF clamping, Lively shims | 8 native / 150 managed | **DONE** |
| **M5: Content Hub & Downloads** | Real-time speed, ETA countdown, atomic ingestion | 8 native / 150 managed | **DONE** |
| **M6: WASAPI Audio & Spanning** | Audio reactivity, multi-monitor spanning, CLI tool | Pending Phase F | **UPCOMING** |
| **M7: Commercial Store Release** | Official Microsoft Store submission | Gate G | **PENDING AUTHORIZATION** |
