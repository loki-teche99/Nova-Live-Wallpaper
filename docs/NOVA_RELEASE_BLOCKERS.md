# NOVA : Live Wallpapers — Release Blockers, Priority Roadmap & Production Gates

**Document ID:** `NOVA-DOC-CORR-008`  
**Classification:** Release Engineering & Compliance Gates  
**Scope:** Production Release Blockers, Priority Hierarchy (P0–P5), and Commercial Prerequisites  
**Date:** November 2026  

---

## 1. Executive Summary

NOVA : Live Wallpapers has achieved source-level architectural integrity and test-verified functionality across its core rendering, power, and storage subsystems. However, a production release—especially for the Microsoft Store and commercial deployment—requires clear, uncompromising quality gates.

This document identifies all current release blockers, outlines the strict engineering priority hierarchy (P0 through P5), and provides the formal legal and packaging prerequisites required before distribution.

---

## 2. Priority Hierarchy (P0 through P5)

Development and release readiness are governed by a strict invariant: **No higher-numbered phase may destabilize a lower-numbered phase.**

```
┌────────────────────────────────────────────────────────────────────────┐
│                      ENGINEERING PRIORITY TIERS                        │
├────┬──────────────────────────────────────────────┬───────────────────┤
│ P0 │ Reliability & Actual Desktop Application     │ ✅ Core Resolved  │
├────┼──────────────────────────────────────────────┼───────────────────┤
│ P1 │ Smart Playback & Live Downloads              │ ✅ Core Resolved  │
├────┼──────────────────────────────────────────────┼───────────────────┤
│ P2 │ Content Hub, Library & Playlists             │ ✅ Core Resolved  │
├────┼──────────────────────────────────────────────┼───────────────────┤
│ P3 │ Developer API & Creator Studio               │ 🟡 Shims Active   │
├────┼──────────────────────────────────────────────┼───────────────────┤
│ P4 │ Multi-Monitor Spanning & Screensaver         │ 🟡 Partial        │
├────┼──────────────────────────────────────────────┼───────────────────┤
│ P5 │ Legal Audit, WACK Certification & Store Gate │ 🔒 Strict Gate    │
└────┴──────────────────────────────────────────────┴───────────────────┘
```

---

### P0: Reliability & Actual Wallpaper Application
- **Status:** **RESOLVED IN SOURCE & VERIFIED**
- **Core Requirements:**
  - `Nova.Agent.exe` single-instance Mutex enforcement.
  - Pure Direct3D 11 `IDXGISwapChain1` presentation directly into `WorkerW`.
  - First-frame handshake: Agent blocks apply confirmation until `FIRST_FRAME_PRESENTED` IPC is received.
  - Direct Media Foundation hardware decoding (`IMFSourceReaderEx`).
  - D3D11 device loss recovery (`DXGI_ERROR_DEVICE_RESET`).
  - No false success banners on failure.
- **Evidence:** 8/8 native tests pass, 150/150 managed tests pass.

---

### P1: Smart Playback & Live Downloads
- **Status:** **RESOLVED IN SOURCE & VERIFIED**
- **Core Requirements:**
  - Event-driven WinEvent foreground detection with 250ms debouncing (no busy polling).
  - True 0.00% CPU standby loop in `nova-renderer.exe` via `MsgWaitForMultipleObjectsEx`.
  - Custom per-app rules (`CustomPauseApps` and `CustomIgnoreApps`).
  - Downloads page with actual byte counts, live speed (MB/s), countdown ETA, and indeterminate stream support.
  - Download isolation: downloads continue smoothly when wallpaper playback is paused.
- **Evidence:** `UserExperienceAndAutoPauseTests.cs` and `RealtimeDownloadProgressTests.cs` pass.

---

### P2: Content Hub, Library & Playlists
- **Status:** **RESOLVED IN SOURCE & VERIFIED**
- **Core Requirements:**
  - Clean unseeded Home dashboard (zero pre-seeded mock records).
  - ACID-compliant SQLite relational persistence (`wallpapers`, `files`, `playlists`).
  - Library relocation and missing file recovery.
  - Downloaded videos eligible for immediate desktop application.
  - Playlist scheduler loop running in `Nova.Agent` (`RunPlaylistSchedulerLoopAsync`) supporting Sequential, Shuffle (with anti-repetition), and Time-of-Day periods.
- **Evidence:** `WallpaperRepositoryTests.cs`, `LibraryServiceTests.cs`, `PlaylistServiceTests.cs` pass.

---

### P3: Developer API & Creator Studio
- **Status:** **PARTIALLY COMPLETE / RUNTIME SHIMS ACTIVE**
- **Core Requirements:**
  - Versioned `window.nova` (v2) runtime API.
  - Cooperative `requestAnimationFrame` frame rate clamping.
  - Strict virtual host origin isolation (`https://nova.local`) with default-deny permissions.
  - Backward-compatible shims for `livelyPropertyListener`, `livelyAudioListener`, and `livelyCurrentTrack`.
- **Remaining Gap (P3 Blocker):**
  - Dynamic XAML UI generation from community `LivelyProperties.json` schemas is not yet implemented. Wallpapers relying on auto-generated settings dialogs run with default property values.

---

### P4: Multi-Monitor Spanning, Screensaver & Advanced Engines
- **Status:** **PARTIAL / NON-BLOCKING FOR SINGLE/MULTI-INDEPENDENT DISPLAYS**
- **Core Requirements:**
  - Independent wallpaper playback per monitor: **VERIFIED**.
  - Negative virtual desktop coordinates (`x < 0`) and Per-Monitor DPI V2: **VERIFIED**.
  - Independent playlist states per display (`MonitorPlaylistState`): **VERIFIED**.
- **Remaining Gaps (P4 Blockers):**
  - Cross-monitor video spanning: Stretching a single video across multiple displays with aspect-ratio letterboxing is not yet implemented in `engine_video.cpp`.
  - Screensaver mode: Launch flag (`--screensaver`) exists, but system screen-saver timeout daemon integration is pending.

---

### P5: Legal Audit, WACK Certification & Store Release
- **Status:** **BLOCKED PENDING EXPLICIT USER AUTHORIZATION & FORMAL AUDIT**
- **Core Requirements:**
  - Absolute ban on unauthorized MSIX packaging or Store submission.
  - Formal third-party legal review of clean-room implementation and SBOM notices.
  - Windows App Certification Kit (WACK) pre-flight scan.

---

## 3. Comprehensive Software Bill of Materials (SBOM)

### 3.1 Managed NuGet Dependencies (.NET 10)

| Package Name | Exact Version | Package License | License Type | Notice / Attribution Requirement |
| :--- | :--- | :--- | :--- | :--- |
| **`Microsoft.Data.Sqlite`** | 11.0.0 | MIT | Permissive | Include MIT copyright notice in legal documentation. |
| **`Microsoft.WindowsAppSDK`** | 2.7.0 | MIT | Permissive | Include Microsoft MIT copyright notice. |
| **`Microsoft.Windows.SDK.BuildTools`** | 10.0.28000.2957| Microsoft Software License | Build Tool | Redistributable binaries permitted per Microsoft EULA. |
| **`Microsoft.Windows.SDK.BuildTools.WinApp`**| 0.8.0 | Microsoft Software License | Build Tool | Build tool only. |
| **`CommunityToolkit.Mvvm`** | 8.4.2 | MIT | Permissive | Include .NET Foundation MIT copyright notice. |
| **`Microsoft.Extensions.DependencyInjection`** | 10.0.0 | MIT | Permissive | Include .NET Foundation MIT notice. |
| **`Microsoft.Extensions.Logging`** | 10.0.0 | MIT | Permissive | Include .NET Foundation MIT notice. |
| **`Microsoft.Extensions.Logging.Console`** | 10.0.0 | MIT | Permissive | Include .NET Foundation MIT notice. |
| **`Serilog`** | 4.2.0 | Apache-2.0 | Permissive | Include Apache 2.0 license text and notice file. |
| **`Serilog.Extensions.Logging`** | 9.0.0 | Apache-2.0 | Permissive | Include Apache 2.0 notice. |
| **`Serilog.Sinks.Console`** | 6.0.0 | Apache-2.0 | Permissive | Include Apache 2.0 notice. |
| **`Serilog.Sinks.File`** | 6.0.0 | Apache-2.0 | Permissive | Include Apache 2.0 notice. |
| **`Microsoft.Web.WebView2`** | 1.0.2903.40 | Microsoft Software License | Redistributable | Redistribute `WebView2Loader.dll` per license. |
| **`xunit`** | 2.9.3 | Apache-2.0 | Test Only | Not distributed in production binaries. |
| **`xunit.runner.visualstudio`** | 3.1.4 | MIT / Apache-2.0 | Test Only | Not distributed in production binaries. |
| **`coverlet.collector`** | 6.0.4 | MIT | Test Only | Not distributed in production binaries. |
| **`Microsoft.NET.Test.Sdk`** | 17.14.1 | Microsoft Software License | Test Only | Not distributed in production binaries. |

---

### 3.2 Native C++20 Platform Libraries

| Library / SDK | Distribution Mechanism | License |
| :--- | :--- | :--- |
| **Direct3D 11 & DXGI** | Windows 10/11 OS Component (`d3d11.dll`, `dxgi.dll`) | Windows OS System License |
| **Windows Media Foundation** | Windows 10/11 OS Component (`mfplat.dll`, `mfreadwrite.dll`) | Windows OS System License |
| **Windows Imaging Component** | Windows 10/11 OS Component (`windowscodecs.dll`) | Windows OS System License |
| **User32 / Kernel32 / Gdi32** | Windows 10/11 OS Component | Windows OS System License |

---

### 3.3 Media, Fonts & Visual Assets
- **Application Icons:** Original iconography located in `assets/` and `src/managed/Nova.App/Assets/`.
- **Sample Media:**
  - `samples/cyberpunk-city/city.mp4`
  - `samples/cyberpunk-rain/rain.mp4`
  - `samples/neon-sunset/sunset.png`
  - **Notice:** Sample files are restricted to local developer testing. They are excluded from default database seeding.

---

### 3.4 Legal & Clean-Room Precautionary Notice
> **Important Legal Disclaimer:**  
> While the codebase contains zero code from Lively Wallpaper or other copyleft repositories, and all dependencies utilize permissive licenses (MIT, Apache 2.0, Microsoft Redistributable), **formal legal/licensing conclusions must be reviewed by qualified intellectual property counsel prior to commercial distribution or Microsoft Store monetization**. Self-certification by an AI or engineering team does not replace formal legal IP clearance.

---

## 4. Master Release Blocker Register

| Blocker ID | Severity | Area | Description | Resolution Path | Release Gate |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **BLK-01** | **BLOCKER** | Packaging / Store | **No MSIX package may be created, signed, or uploaded without explicit user authorization.** | Maintain strict source-only testing until authorized. | Gate G |
| **BLK-02** | **BLOCKER** | Licensing | Formal IP and SBOM clearance review by legal counsel. | Prepare complete notice bundle (`THIRD_PARTY_NOTICES.txt`). | Gate G |
| **BLK-03** | Medium | Web Studio | Lack of dynamic UI generator for `LivelyProperties.json`. | Render property dialogs in `StudioPage.xaml` for community themes. | Phase P3 |
| **BLK-04** | Medium | Graphics | Cross-monitor video spanning with letterboxing across mixed resolutions. | Implement virtual viewport letterboxing in `engine_video.cpp`. | Phase P4 |
| **BLK-05** | Low | System | Dedicated command-line automation binary (`nova-cli.exe`). | Expose Named Pipe IPC client wrapper for scripting. | Phase P4 |

---

## 5. Production Readiness Verdict

```
╔════════════════════════════════════════════════════════════════════════╗
║                     PRODUCTION READINESS VERDICT                       ║
╠════════════════════════════════════════════════════════════════════════╣
║  P0 (Reliability & Core Apply):      APPROVED (Source Verified)        ║
║  P1 (Smart Playback & Downloads):    APPROVED (Source Verified)        ║
║  P2 (Content Hub & Playlists):       APPROVED (Source Verified)        ║
║  P3 (Developer API & Studio):        PROVISIONAL (Runtime Shims Active)║
║  P4 (Multi-Monitor & Advanced):      PROVISIONAL (Spanning Pending)    ║
║  P5 (Store & Packaging Gate):        BLOCKED (Pending User Auth & IP)  ║
║                                                                        ║
║  OVERALL STORE DEPLOYMENT STATUS:    GATE CLOSED (Awaiting Auth)       ║
╚════════════════════════════════════════════════════════════════════════╝
```
