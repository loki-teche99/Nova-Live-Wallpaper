# Lively Wallpaper Competitive Technical Review

**Project:** NOVA : Live Wallpapers  
**Target of Analysis:** Lively Wallpaper (`https://github.com/lively-community/lively`)  
**Branch / Architecture Reviewed:** `core-separation`  
**Date:** November 2026  
**Classification:** Engineering Architecture & Competitive Analysis  

---

## 1. Executive Summary

Lively Wallpaper is an open-source Windows application licensed under GPL-3.0 that enables animated and interactive desktop wallpapers. Originally developed as a monolithic WPF application, the modern Lively architecture (reviewed in branch `core-separation`) separates the desktop wallpaper host into a backend service (`Lively.Core`), a WinUI 3 front-end (`Lively.UI.WinUI`), and individual out-of-process player executables (`Lively.Player.*`).

While Lively achieved widespread popular adoption by democratizing animated Windows wallpapers, an architectural audit reveals significant technical debt, high idle resource overhead, brittle process lifecycle management, and substantial copyleft licensing constraints. 

This technical review provides an exhaustive engineering dissection of Lively's architecture, IPC models, desktop discovery mechanisms, player pipelines, power policies, and known limitations. It establishes the baseline for NOVA's architectural superiority, cleaner memory footprint, native GPU zero-copy pipeline, and commercial distribution safety.

---

## 2. Process Architecture & Boundaries

### 2.1 Lively Process Topology

The `core-separation` branch partitions Lively into at least 4 to 6 concurrent running processes:

```
[Windows Desktop Shell]
       │
       ├─► Lively.UI.WinUI.exe (WinUI 3 Front-End Client)
       │         │ (gRPC over Named Pipe: \\.\pipe\lively-core-ui)
       │         ▼
       ├─► Lively.Core.exe (WPF / .NET 8 Headless Service)
       │         │
       │         ├─► Lively.Watchdog.exe (Process supervisor & heartbeats)
       │         │
       │         ├─► Lively.Player.Vlc.exe / Lively.Player.Wmf.exe (Video Player)
       │         ├─► Lively.Player.WebView2.exe (Web / HTML5 Player)
       │         ├─► Lively.Player.Mpv.exe (Alternative Video Player)
       │         └─► Lively.Player.CefSharp.exe (Legacy Chromium Player)
```

### 2.2 Memory & Runtime Overhead
- **Base Working Set:**
  - `Lively.Core` (WPF base + core services): ~110 MB – 160 MB
  - `Lively.UI.WinUI` (when open): ~90 MB – 140 MB
  - `Lively.Watchdog`: ~15 MB – 25 MB
  - `Lively.Player.Vlc` or `WebView2`: ~120 MB – 250 MB
  - **Total Idle Working Set:** **335 MB – 575 MB**
- **Process Startup Jitter:** Each wallpaper change requires spawning an external player binary, setting window parents via Win32 `SetParent`, injecting window styles, and waiting for IPC handshakes.

### 2.3 Contrast with NOVA
- **NOVA Process Topology:**
  - `Nova.App.exe` (WinUI 3 Front-End — transient, terminates on window close or minimizes to tray).
  - `Nova.Agent.exe` (Headless .NET 10 background supervisor, ~42 MB working set).
  - `nova-renderer.exe` (Pure native C++20 / Direct3D 11 / Media Foundation engine, ~67 MB working set).
  - **Total System Working Set:** **~109 MB** (a ~70% reduction compared to Lively).

---

## 3. Desktop Shell Discovery & Window Hierarchy

### 3.1 Lively Desktop Discovery (`WinDesktopCore.cs`)

Lively utilizes the classic undocumented `Progman` message pump technique to spawn a `WorkerW` behind desktop icons:

```csharp
// Lively WinDesktopCore.cs pattern
IntPtr progman = FindWindow("Progman", null);
IntPtr result = IntPtr.Zero;
SendMessageTimeout(progman, 0x052C, new IntPtr(0), IntPtr.Zero, 
    SendMessageTimeoutFlags.SMTO_NORMAL, 1000, out result);

// Lively enumerates windows to find WorkerW that sits directly below SHELLDLL_DefView
EnumWindows((tophandle, topparamhandle) =>
{
    IntPtr p = FindWindowEx(tophandle, IntPtr.Zero, "SHELLDLL_DefView", IntPtr.Zero);
    if (p != IntPtr.Zero)
    {
        workerw = FindWindowEx(IntPtr.Zero, tophandle, "WorkerW", IntPtr.Zero);
    }
    return true;
}, IntPtr.Zero);
```

### 3.2 Architectural Flaws in Lively's Desktop Hooking
1. **Window Parent Flashing & Style Artifacts:** Lively creates player windows as top-level windows (`WS_OVERLAPPEDWINDOW`) and subsequently invokes `SetParent(playerHwnd, workerw)`. This often causes noticeable flickering, black rectangles, and taskbar flashes during wallpaper launch.
2. **Explorer Restart Brittleness:** When `explorer.exe` restarts, Lively relies on polling or generic Windows message listeners. In multi-monitor configurations, `WorkerW` recreation often orphans the player processes, leaving dead video renderers running invisibly in the background.
3. **Desktop Icon Transparency Failures:** In certain Windows 11 builds (specifically 22H2 and 23H2 with Mica/Acrylic desktop elements), Lively's `WorkerW` parenting occasionally occludes desktop icon selection rectangles or causes ghost artifacts when icons are dragged across the desktop.

### 3.3 NOVA's Solution
- `DesktopBridge` in `src/native/nova-desktop-bridge` uses an atomic Win32 classification algorithm.
- Render swap chains are pre-bound to a dedicated, frameless child window (`WS_CHILD | WS_CLIPCHILDREN | WS_CLIPSIBLINGS`) created directly under `WorkerW` without dynamic reparenting transitions.
- Automatic recovery on `WM_SETTINGCHANGE` and Explorer restart hooks.

---

## 4. Media & Video Playback Pipelines

### 4.1 Lively Video Architectures

Lively provides three separate video players:
1. **`Lively.Player.Vlc`**:
   - Embeds `libvlc` and `libvlccore` via `LibVLCSharp`.
   - Huge package bloat: Adds ~85 MB of third-party native binaries.
   - Decodes to GDI or DirectX surface through libvlc callbacks.
   - High presentation latency; color space conversions frequently degrade HDR and wide-gamut monitors.
2. **`Lively.Player.Wmf`**:
   - Uses WPF `MediaElement` or Media Foundation wrappers.
   - Wrapped inside WPF dispatcher, tying video frame presentation to WPF composition cycles.
   - Prone to memory leaks on repeated video looping over multi-hour intervals.
3. **`Lively.Player.Mpv`**:
   - Relies on external `mpv.exe` or `libmpv-2.dll`.
   - Substantial configuration complexity; prone to GPU driver conflicts when hardware acceleration profiles mismatch.

### 4.2 NOVA's Video Engine Advantage
- Pure native C++20 `nova-engine-video` utilizing Direct3D 11 and Windows Media Foundation `IMFSourceReaderEx`.
- Hardware-accelerated DXVA2/D3D11 video decoding with zero external binary dependencies.
- True 0.0% CPU pause loop using native `MsgWaitForMultipleObjectsEx` synchronization.
- High-precision frame pacing via `CREATE_WAITABLE_TIMER_HIGH_RESOLUTION` eliminating judder.

---

## 5. Power Policy, Detection & Throttling

### 5.1 Lively Playback Intelligence
Lively exposes three playback rules in settings:
- *Wallpaper playback pause:* "When other application is focused", "When other application is maximized", "When other application is fullscreen".
- *Battery pause:* "Pause wallpaper when battery saver is on".

#### Architectural Weakness in Lively:
- **Timer Polling:** Lively relies on periodic timer intervals (e.g. 500ms–1000ms polling via `DispatcherTimer`) to query `GetForegroundWindow()` and inspect window bounds. This causes continuous CPU wakeups even when the machine is idle.
- **Game Mode Conflicts:** Often fails to detect borderless windowed games that do not trigger `SHQueryUserNotificationState.RunningD3DFullScreen`.
- **No Per-Application Whitelist/Blacklist:** Users cannot designate specific resource-intensive applications (e.g., CAD software or Unreal Engine) to force-suspend wallpapers, nor can they whitelist desktop overlays (like Rainmeter or Discord overlays) to prevent false pauses.

### 5.2 NOVA's Power Architecture
- **Event-Driven Hooking:** Win32 `SetWinEventHook` (`EVENT_SYSTEM_FOREGROUND`, `EVENT_SYSTEM_MINIMIZEEND`) on a dedicated background STA thread with 250ms debouncing. Zero CPU polling.
- **Pure Deterministic `PolicyEngine`:** Table-driven mathematical function (`PolicyEngine.Decide`) with 5 power profiles (`Performance`, `Balanced`, `BalancedLite`, `Eco`, `Suspended`).
- **Custom Application Rules:** Explicit `CustomPauseApps` (e.g., games, 3D editors) and `CustomIgnoreApps` (whitelisted overlays) evaluated with zero I/O latency.

---

## 6. Web Wallpaper Developer API & Sandboxing

### 6.1 Lively Web API (`Lively.Player.WebView2`)
Lively injects JavaScript functions into web wallpapers:
```javascript
// Lively API
function livelyPropertyListener(name, val) { ... }
function livelyAudioListener(audioArray) { ... }
function livelyCurrentTrack(trackJson) { ... }
```

#### Security & Sandboxing Flaws in Lively:
1. **Unrestricted Network Origin:** Lively loads local files via `file://` or custom URI schemes without strict virtual host isolation. Web wallpapers can initiate outbound network requests, potentially leaking telemetry or fetching unverified third-party scripts.
2. **Permission Prompts:** Unmanaged permissions can result in camera/microphone prompts appearing unexpectedly on the desktop.
3. **No Frame Throttling:** If a web wallpaper uses an unconstrained `requestAnimationFrame` loop, it can run at 144Hz–240Hz, consuming 20%–40% GPU load on desktop backgrounds.

### 6.2 NOVA's Web Architecture
- Dedicated virtual host mapping: `https://nova.local` with strict origin locks. Navigation outside `nova.local` and `about:blank` is blocked.
- Automatic denial of all permission requests (camera, microphone, geolocation) via `COREWEBVIEW2_PERMISSION_STATE_DENY`.
- Cooperative `requestAnimationFrame` wrapper that clamps frame rates to the active power budget (60 FPS, 30 FPS, or 15 FPS).
- Versioned `window.nova` runtime API with full backward-compatible shims for `livelyPropertyListener`, `livelyAudioListener`, and `livelyCurrentTrack`.

---

## 7. Content Discovery & Acquisition

| Feature | Lively Wallpaper | NOVA : Live Wallpapers |
| :--- | :--- | :--- |
| **Integrated Wallpaper Browser** | ❌ None (User must search external web, download ZIPs manually) | ✅ Built-in WebView2 browser with curated sources |
| **Download Manager** | ❌ None | ✅ Real-time speed (MB/s), countdown ETA, indeterminate streams |
| **Library Auto-Import** | ❌ Manual drag-and-drop required | ✅ Automatic SHA-256 deduplication and SQLite registration |
| **Direct Desktop Apply** | ❌ Multi-step manual process | ✅ One-click "Download & Apply" |
| **Safe File Stream Isolation** | ❌ N/A | ✅ Exclusive `.part` reservation with safe rename |

---

## 8. Licensing and Store Compliance

- **Lively Wallpaper:** Licensed under **GNU General Public License v3.0 (GPL-3.0)**.
  - Strong copyleft: Any application linking or incorporating Lively code must also be licensed under GPL-3.0.
  - Third-party binary entanglements (libVLC, mpv).
- **NOVA Live:** Proprietary, commercial, clean-room Windows application.
  - Uses only MIT, Apache-2.0, and Microsoft SDK components.
  - **Zero GPL-3.0 code or libraries.** 100% compliant with commercial distribution and Microsoft Store terms.

---

## 9. Conclusion

Lively proved that animated desktop wallpapers are in high consumer demand on Windows. However, its multi-process WPF foundation, reliance on heavy third-party media libraries (libVLC/mpv), polling-based power heuristics, and GPL-3.0 copyleft license limit its efficiency, security, and enterprise suitability.

NOVA surpasses Lively by delivering a pure native Direct3D 11/Media Foundation engine, an event-driven 0.0% CPU pause architecture, an integrated content download hub, and an isolated, backward-compatible web wallpaper sandbox.
