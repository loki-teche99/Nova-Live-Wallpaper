# NOVA : Live Wallpapers — Developer API & Community Compatibility Matrix

**Document ID:** `NOVA-DOC-CORR-007`  
**Classification:** API Specification & Compatibility Audit  
**Subject:** Technical Specification of `window.nova` and Community Lively Compatibility Shims  
**Date:** November 2026  

---

## 1. Executive Summary

Previous claims of *"100% compatibility with Lively Wallpaper"* were overbroad. While NOVA implements JavaScript shims that invoke the three standard global callbacks used by community web wallpapers (`livelyPropertyListener`, `livelyAudioListener`, and `livelyCurrentTrack`), full compatibility requires supporting JSON property schemas, custom UI generation, and media control protocols.

This document replaces unsupported claims with a rigorous **API Compatibility Matrix**, documenting what is fully supported, what is shimmed, and what remains unsupported.

---

## 2. API Architecture & Security Model

NOVA’s web wallpaper engine (`src/native/nova-engine-web`) hosts HTML5/WebGL wallpapers inside Microsoft WebView2 with a hardened security boundary:

1. **Virtual Host Origin Isolation:**
   - Wallpapers are served strictly mapped to `https://nova.local`.
   - Outbound navigations outside `nova.local` and `about:blank` are unconditionally intercepted and canceled.
2. **Default-Deny Permissions:**
   - Camera, microphone, and geolocation requests are rejected via `COREWEBVIEW2_PERMISSION_STATE_DENY`.
3. **Cooperative Frame Rate Throttling:**
   - Injected wrapper intercepts `window.requestAnimationFrame`, clamping animation cycles to the active power budget (60 FPS, 30 FPS, or 15 FPS) to eliminate runaway GPU load.
4. **Primary API Namespace:**
   - The official, versioned developer API is exposed on `window.nova`.

---

## 3. Comprehensive API Compatibility Matrix

| API / Feature | Expected Arguments | Timing & Semantics | Actual NOVA Implementation | Compatibility Status | Unsupported Behaviors & Limitations |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **`window.livelyPropertyListener`** | `(name: string, val: any)` | Fired when the user changes a customizable property (color, slider, toggle). | Injected script listens for property updates from the host and dispatches `window.livelyPropertyListener(name, val)`. | **COMPATIBLE (Runtime Shim)** | Auto-generating XAML sliders/pickers from `LivelyProperties.json` is not yet supported. Values must be passed via Studio or host API. |
| **`window.livelyAudioListener`** | `(audioArray: float[])` | Fired on audio playback with 128 normalized FFT frequency bands (values 0.0 to 1.0). | Injected script calls `window.livelyAudioListener(audioArray)` whenever `SendAudioSpectrum` is invoked. | **COMPATIBLE (Runtime Shim)** | WASAPI loopback audio capture loop is currently under development in Phase F; static/simulated audio feeds pass cleanly. |
| **`window.livelyCurrentTrack`** | `(trackJson: string)` | Fired when system media playback changes (title, artist, album, thumbnail). | Injected script dispatches `window.livelyCurrentTrack(trackJson)` with serialized JSON payload. | **COMPATIBLE (Runtime Shim)** | Windows System Media Transport Controls (SMTC) listener must be active to stream live track metadata. |
| **`LivelyProperties.json` Schema** | JSON schema defining UI sliders, colors, dropdowns, folder pickers. | Parsed by Lively UI to dynamically generate customization settings panes. | Not parsed by NOVA UI. NOVA uses parameterized Studio templates. | **UNSUPPORTED** | Community wallpapers relying on dynamic XAML property controls will run with default values unless modified via `window.nova`. |
| **`livelySystemInformation`** | System CPU %, RAM %, battery status. | Polled and pushed to web wallpapers. | Exposed via typed `window.nova.system` object (`{ onBattery, batteryPct, theme }`). | **PARTIALLY COMPATIBLE** | Property naming differs (`window.nova.system` vs global Lively object). |
| **Wallpaper Custom IPC** | Chromium IPC message channels (`chrome.webview.postMessage`). | Custom bidirectional communication between wallpaper and backend. | Standard `postMessage` allowed, but custom Lively backend handlers do not exist in NOVA. | **UNSUPPORTED** | Wallpapers attempting to invoke Lively-specific C# handlers will receive no response. |

---

## 4. NOVA Native API Specification (`window.nova` Version 2)

NOVA introduces a modern, typed API namespace designed to supersede legacy ad-hoc global functions:

```javascript
window.nova = {
    version: 2,
    profile: "balanced",       // "performance" | "balanced" | "balanced_lite" | "eco" | "suspended"
    fpsCap: 60,                // Current frame rate cap (60, 30, 15)
    scale: 1.0,                // Resolution scaling factor (0.5 to 1.0)
    isPaused: false,           // True when wallpaper is suspended
    audioAllowed: false,       // True if audio permissions are granted
    spectrum: [],              // 128-band normalized audio FFT array
    nowPlaying: null,          // { title, artist, album, artworkUrl }
    pointer: { x: 0, y: 0 },   // Live desktop cursor coordinates
    properties: {},            // Active wallpaper property values
    system: {
        onBattery: false,
        batteryPct: 100,
        theme: "dark"
    },

    // Event registration methods
    onProfileChange: function(callback) { ... },
    onPropertyChange: function(callback) { ... },
    onAudioData: function(callback) { ... },
    onNowPlaying: function(callback) { ... }
};
```

### Advantages over Legacy Lively API:
1. **Single Unified Object:** Eliminates pollution of the global `window` scope with multiple uncoordinated listener functions.
2. **Deterministic Power Integration:** Wallpapers can listen for `onProfileChange` to reduce particle counts, disable expensive post-processing shaders, or halt physics simulations when on battery power.
3. **Cooperative Frame Throttling:** Automatically clamped without requiring custom wallpaper code.

---

## 5. Verification Test Evidence

| Test Method | Target Component | Verification Outcome |
| :--- | :--- | :--- |
| `Test_WebEngine_LifecycleAndContract` | `nova-engine-web` / `engine_web.cpp` | Verifies script injection, `SetProperty`, `SendAudioSpectrum`, `SendNowPlaying`, and pause/resume lifecycle. **PASS**. |
| `StudioPackageTests` | `packages/web-runtime/` | Verifies packaging and template validation for `audio-reactive.html`, `aurora-particles.html`, `model-viewer.html`, and `parallax.html`. **PASS**. |

---

## 6. Community Wallpaper Compatibility Guidelines

When loading third-party community wallpapers:
1. **HTML5 / WebGL Canvas:** Fully compatible.
2. **Audio Visualizers:** Compatible when audio frequency arrays are provided.
3. **Property Controls:** Wallpapers using hardcoded default properties run seamlessly; wallpapers requiring interactive user customization via `LivelyProperties.json` require porting properties to `window.nova`.
