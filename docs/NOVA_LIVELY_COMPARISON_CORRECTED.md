# NOVA vs Lively Wallpaper — Corrected Technical Comparison & Architectural Review

**Document ID:** `NOVA-DOC-CORR-001`  
**Classification:** Corrected Architectural Audit  
**Target:** Lively Wallpaper (`lively-community/lively`, branch `core-separation`) vs NOVA : Live Wallpapers  
**Date:** November 2026  

---

## 1. Executive Summary & Purpose of Revision

Earlier internal engineering summaries contained several unsupported claims, overgeneralized conclusions, and inaccurate characterizations regarding Lively Wallpaper. Specifically:
1. Lively was erroneously described as having no content-discovery or download capabilities. In fact, Lively features an integrated **Gallery Client** and **HttpDownloadService** for downloading community wallpapers.
2. Broad performance metrics (such as memory working set and CPU percentages) were cited without controlled, side-by-side, identical-environment benchmark traces.
3. Full compatibility with Lively's community wallpaper API was asserted based solely on a subset of JavaScript function shims.

This corrected document supersedes previous comparisons. It is based upon direct inspection of the open-source Lively codebase (`lively-community/lively`, branch `core-separation`), official documentation, and the actual NOVA source tree.

---

## 2. Content Acquisition & Download Architecture: Real Distinction

A precise technical distinction must be maintained between the different forms of content discovery, acquisition, and management:

```
┌───────────────────────────────────────┬──────────────────────────────────────────┬──────────────────────────────────────────┐
│ Content Modality                      │ Lively Wallpaper Implementation          │ NOVA : Live Wallpapers Implementation    │
├───────────────────────────────────────┼──────────────────────────────────────────┼──────────────────────────────────────────┤
│ 1. Gallery-Based Discovery & Download │ ✅ Built-in Gallery client               │ ⚠️ Planned first-party gallery endpoint.  │
│                                       │ (`Lively.Gallery`, `HttpDownloadService`).│ Currently relies on web sources & local  │
│                                       │ Downloads community .zip/.lively bundles │ library storage.                         │
│                                       │ from GitHub/cloud storage.               │                                          │
├───────────────────────────────────────┼──────────────────────────────────────────┼──────────────────────────────────────────┤
│ 2. General-Purpose Web Browsing       │ ❌ None. Users cannot browse external    │ ✅ Built-in WebView2 browser             │
│                                       │ websites (e.g., Moewalls, Pixabay,       │ (`OnlinePage.xaml`). Users can browse,   │
│                                       │ Pexels) inside Lively to find videos.    │ intercept video URLs, and download files.│
├───────────────────────────────────────┼──────────────────────────────────────────┼──────────────────────────────────────────┤
│ 3. Download Progress & Ingestion      │ Streams ZIP packages via HttpClient;     │ Real-time speed (MB/s), countdown ETA,   │
│                                       │ progress bar tracks package bytes.       │ indeterminate stream handling, .part     │
│                                       │ Unpacks to Library folder.               │ reservation, and SQLite metadata indexing│
├───────────────────────────────────────┼──────────────────────────────────────────┼──────────────────────────────────────────┤
│ 4. Local File Import                  │ Drag-and-drop or Windows FilePicker.     │ Windows FilePicker, bulk import, and     │
│                                       │ Reads metadata from file/zip header.     │ integrity relocation in SQLite.          │
├───────────────────────────────────────┼──────────────────────────────────────────┼──────────────────────────────────────────┤
│ 5. Embedded Website Wallpapers        │ Supported: enters a raw URL to display   │ Supported: URL navigation in             │
│                                       │ as live wallpaper via WebView2 player.   │ `nova-engine-web`.                       │
└───────────────────────────────────────┴──────────────────────────────────────────┴──────────────────────────────────────────┘
```

### Direct Evidence from Lively Source
- `Lively.Common/Services/HttpDownloadService.cs`: Implements asynchronous HTTP chunk streaming with `Progress<double>` callbacks.
- `Lively.Gallery/ViewModels/GalleryViewModel.cs`: Fetches remote JSON collections, presents categorized wallpaper cards, and triggers package downloads.
- **Accurate Conclusion:** Lively has well-engineered gallery-based content acquisition for its curated ecosystem. NOVA’s advantage is not the absence of downloads in Lively, but NOVA's **integrated general-purpose browser** allowing users to discover and download raw video media directly from arbitrary third-party websites without leaving the application.

---

## 3. Process Architecture & Window Hierarchy

### 3.1 Lively Architecture (`core-separation` branch)
Lively partitions its components across multiple processes:
- `Lively.Core.exe`: Headless service managing desktop hooks (`WinDesktopCore.cs`), monitor topology, and player process lifecycles.
- `Lively.UI.WinUI.exe`: Modern WinUI 3 front-end connecting to Core over Named Pipes using gRPC / Protocol Buffers (`Lively.Grpc.Common`).
- `Lively.Watchdog.exe`: Process monitor ensuring recovery if Core terminates unexpectedly.
- Player Subprocesses:
  - `Lively.Player.Vlc.exe`: LibVLCSharp wrapper.
  - `Lively.Player.Wmf.exe`: WPF / MediaElement wrapper.
  - `Lively.Player.WebView2.exe`: Microsoft Edge WebView2 runtime.
  - `Lively.Player.Mpv.exe`: mpv wrapper.

### 3.2 NOVA Architecture
NOVA employs a two-process persistent runtime:
- `Nova.Agent.exe`: Headless .NET 10 background supervisor managing named-pipe IPC (`AgentIpcServer.cs`), event-driven power policies (`PolicyEngine.cs`), and multi-monitor renderer instances (`RendererSupervisor.cs`).
- `nova-renderer.exe`: Pure C++20 native renderer binding Direct3D 11 swap chains directly into the desktop window tree (`WorkerW` child).
- `Nova.App.exe`: Transient WinUI 3 configuration client.

### 3.3 Shell Hooking & Desktop Discovery
- **Lively (`WinDesktopCore.cs`):** Spawns `WorkerW` using `SendMessageTimeout(progman, 0x052C, ...)`, enumerates top-level windows via `EnumWindows`, locates the `WorkerW` behind `SHELLDLL_DefView`, and reparents the player process top-level window via Win32 `SetParent`.
- **NOVA (`desktop_bridge.cpp`):** Spawns `WorkerW` via `0x052C`, locates the sibling `WorkerW`, and creates the renderer window directly as a child (`WS_CHILD | WS_CLIPCHILDREN | WS_CLIPSIBLINGS`) under `WorkerW` without dynamic top-level reparenting.

---

## 4. Video & Rendering Subsystems

### 4.1 Lively Video Engines
- **LibVLC (`Lively.Player.Vlc`):**
  - Advantage: Broad container and codec support out of the box (MKV, WebM, VP9, AVI).
  - Trade-off: Bundles substantial native DLLs (`libvlc.dll`, `libvlccore.dll`, plugins, ~85 MB). Frames undergo software memory marshalling before presentation.
- **WMF (`Lively.Player.Wmf`):**
  - Advantage: Uses OS-provided Media Foundation.
  - Trade-off: Hosted inside a WPF window, subjecting video frame presentation to the WPF compositor dispatcher.

### 4.2 NOVA Video Engine (`nova-engine-video`)
- Direct C++20 Media Foundation pipeline: `IMFSourceReaderEx` configured with `MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS` and DXVA2 hardware acceleration.
- Video surfaces feed an `IDXGISwapChain1` using `DXGI_SWAP_EFFECT_FLIP_DISCARD`.
- Frame pacing driven by kernel-level waitable timers (`CREATE_WAITABLE_TIMER_HIGH_RESOLUTION`).
- Trade-off: Relies on Windows Media Foundation platform codecs. Playing uncommon formats (such as AV1 or VP9) requires the corresponding Microsoft Store Video Extension to be installed on Windows.

---

## 5. Power Management & Playback Policies

### 5.1 Lively Playback Monitoring
- Uses Win32 window state checks, `SHQueryUserNotificationState`, and `EVENT_SYSTEM_FOREGROUND` hooks to pause playback when applications take focus or enter fullscreen.
- Provides global settings: Pause on focused app, pause on maximized app, pause on fullscreen app, pause on battery.
- Does not expose granular per-process ignore lists (whitelisting translucent desktop overlays) in standard settings.

### 5.2 NOVA Playback Monitoring
- `ForegroundAppDetector.cs`: Uses Win32 `SetWinEventHook` (`EVENT_SYSTEM_FOREGROUND`, `EVENT_SYSTEM_MINIMIZEEND`) on a dedicated background STA thread with 250ms debouncing.
- `PolicyEngine.cs`: Pure deterministic function evaluating 5 power profiles (`Performance`, `Balanced`, `BalancedLite`, `Eco`, `Suspended`).
- Granular per-app rules:
  - `CustomPauseApps`: Unconditionally suspends wallpaper when specified processes take focus.
  - `CustomIgnoreApps`: Whitelists overlays (e.g. widgets, chat overlays) to prevent false pauses.
- Standby state in `nova-renderer.exe`: Blocks on `MsgWaitForMultipleObjectsEx`, halting rendering loop and swap chain presents completely.

---

## 6. Corrected Feature Matrix

| Capability | Lively Wallpaper (Source: `core-separation`) | NOVA : Live Wallpapers (Source Tree) | Status / Verdict |
| :--- | :--- | :--- | :--- |
| **Community Wallpaper Gallery** | Built-in Gallery client (`Lively.Gallery`) streaming ZIP packages via HTTP. | Planned; currently relies on local files and online browser. | **Lively Advantage** |
| **In-App Web Browser for Arbitrary Media**| Not available; relies on external web browser. | Integrated WebView2 browser with stream capture and download manager. | **NOVA Advantage** |
| **Real-Time Download Tracking** | Percentage progress via `HttpDownloadService`. | Speed (MB/s), ETA countdown, indeterminate streams, rate-limited to 180ms. | **NOVA Advantage** |
| **Native Video Pipeline** | LibVLC wrapper or WPF `MediaElement` / mpv. | Pure native C++20 Direct3D 11 + Media Foundation `IMFSourceReaderEx`. | **NOVA Advantage** |
| **Codec Breadth Out-of-the-Box** | High (bundled libVLC handles VP9, MKV, AV1 without system codecs). | Medium (requires Windows OS Media Foundation codecs/extensions). | **Lively Advantage** |
| **Zero-Power Standby Implementation** | Event hooks and window state checks; pauses player render loop. | Event-driven WinEvent hook + blocking `MsgWaitForMultipleObjectsEx` sleep. | **Both Implement Pause** (NOVA eliminates out-of-process reparenting) |
| **Per-App Process Whitelist/Blacklist** | Basic per-app pause configuration. | `CustomPauseApps` (enforce suspend) and `CustomIgnoreApps` (whitelist overlays). | **NOVA Advantage** |
| **Web Wallpaper Sandboxing** | Loads local files via `file://` or custom protocol. | Strict virtual host mapping (`https://nova.local`) with default-deny permissions. | **NOVA Advantage** |
| **Developer Customization Dialogs** | Dynamically generates XAML UI from `LivelyProperties.json`. | Parameterized Studio templates; dynamic property UI from JSON not yet implemented. | **Lively Advantage** |
| **Licensing** | GNU General Public License v3.0 (GPL-3.0). | Proprietary clean-room commercial software. | **Different Target Models** |

---

## 7. Conclusion

Lively Wallpaper is a mature, capable live wallpaper ecosystem with strong community gallery support and broad codec compatibility via libVLC. 

NOVA differentiates itself not by claiming Lively lacks core functionality, but through **architectural efficiency**:
1. Eliminating heavy third-party player runtimes in favor of pure Direct3D 11 and Windows Media Foundation.
2. Integrating a general-purpose web browser for open-ended wallpaper discovery.
3. Enforcing strict virtual host sandboxing for web wallpapers.
4. Implementing a clean-room, proprietary architecture free of copyleft licensing restrictions.
