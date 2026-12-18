# NOVA : Live Wallpapers — Web Wallpaper API & Community Compatibility Evidence

**Document ID:** `NOVA-DOC-FINAL-006`  
**Classification:** Web API & Sandbox Audit  
**Scope:** Verification of `window.nova` v2, Runtime Community Shims, Security Isolation, and Unsupported Features  
**Date:** November 2026  
**Status Verdict:** `SOURCE-VERIFIED`, `UNIT-TESTED`, `SELECTED-COMPATIBILITY-ONLY`  

---

## 1. Executive Summary

NOVA : Live Wallpapers provides a secure, hardware-accelerated HTML5/WebGL wallpaper host powered by Microsoft WebView2. While earlier reports claimed "100% compatibility" with community Lively web wallpapers, this report provides a factual audit demonstrating **selected runtime compatibility** through explicit shim layers, alongside a clear register of unsupported community features.

---

## 2. API Architecture & Sandbox Enforcement

The native web engine (`src/native/nova-engine-web/src/engine_web.cpp`) configures WebView2 with four core security boundaries:

```
┌────────────────────────────────────────────────────────────────────────┐
│                        WEB ENGINE SANDBOX MATRIX                       │
├──────────────────────────┬─────────────────────────────────────────────┤
│ Virtual Host Mapping     │ https://nova.local -> Package directory     │
├──────────────────────────┼─────────────────────────────────────────────┤
│ Navigation Fence         │ Cancels any URI != about:blank & nova.local │
├──────────────────────────┼─────────────────────────────────────────────┤
│ Permission Guard         │ COREWEBVIEW2_PERMISSION_STATE_DENY (all)    │
├──────────────────────────┼─────────────────────────────────────────────┤
│ Frame Rate Clamping      │ Cooperative window.requestAnimationFrame    │
└──────────────────────────┴─────────────────────────────────────────────┘
```

### Injected Runtime Script Structure (`InjectNovaRuntimeApi`):
```javascript
window.nova = {
    version: 2,
    profile: "balanced",
    fpsCap: 60,
    scale: 1.0,
    isPaused: false,
    audioAllowed: false,
    spectrum: [],
    nowPlaying: null,
    pointer: { x: 0, y: 0 },
    properties: {},
    system: { onBattery: false, batteryPct: 100, theme: "dark" },
    
    // Listeners
    onProfileChange: function(fn) { ... },
    onPropertyChange: function(fn) { ... },
    onAudioData: function(fn) { ... },
    onNowPlaying: function(fn) { ... },

    // Community dispatchers (dispatches to global callbacks if defined)
    _dispatchProperty: function(name, val) {
        this.properties[name] = val;
        if (typeof window.livelyPropertyListener === 'function') {
            try { window.livelyPropertyListener(name, val); } catch(e){}
        }
    },
    _dispatchAudio: function(audioArray) {
        this.spectrum = audioArray;
        if (typeof window.livelyAudioListener === 'function') {
            try { window.livelyAudioListener(audioArray); } catch(e){}
        }
    },
    _dispatchNowPlaying: function(trackJson) {
        this.nowPlaying = trackJson;
        if (typeof window.livelyCurrentTrack === 'function') {
            var arg = (typeof trackJson === 'string') ? trackJson : JSON.stringify(trackJson);
            try { window.livelyCurrentTrack(arg); } catch(e){}
        }
    }
};
```

---

## 3. Detailed Callback Verification

### 3.1 `livelyPropertyListener(name, val)`
- **Behavior:** Dispatched when the user adjusts a wallpaper property.
- **Native Method:** `WebEngine::SetProperty(std::wstring_view name, std::wstring_view jsonValue)`.
- **Implementation:** Executes script `window.nova._dispatchProperty('<name>', <jsonValue>)`.
- **Verified Result:** The shim updates `window.nova.properties[name]` and invokes `window.livelyPropertyListener(name, val)` if present on the global window.
- **Limitation:** Dynamic settings generation from `LivelyProperties.json` is not implemented in NOVA UI; values must be passed via Studio templates or host scripts.

---

### 3.2 `livelyAudioListener(audioArray)`
- **Behavior:** Dispatched on audio playback with 128 normalized FFT frequency bands.
- **Native Method:** `WebEngine::SendAudioSpectrum(const float* bands, size_t count)`.
- **Implementation:** Executes script `window.nova._dispatchAudio([bands...])`.
- **Verified Result:** The shim updates `window.nova.spectrum` and invokes `window.livelyAudioListener(audioArray)` if defined.
- **Test Evidence:** Verified in `tests/native/main_tests.cpp` (Test 8: `Test_WebEngine_LifecycleAndContract`).

---

### 3.3 `livelyCurrentTrack(trackJson)`
- **Behavior:** Dispatched on track change with media title, artist, album, and artwork.
- **Native Method:** `WebEngine::SendNowPlaying(std::wstring_view trackJson)`.
- **Implementation:** Executes script `window.nova._dispatchNowPlaying(<trackJson>)`.
- **Verified Result:** The shim updates `window.nova.nowPlaying` and invokes `window.livelyCurrentTrack(trackJson)`.

---

## 4. Register of Unsupported Features

To prevent false expectations, the following community features are explicitly documented as **UNSUPPORTED**:

| Feature / Protocol | Description in Lively | Status in NOVA | Technical Reason |
| :--- | :--- | :--- | :--- |
| **`LivelyProperties.json` UI** | Auto-generates XAML sliders, color pickers, and dropdowns. | **UNSUPPORTED** | NOVA uses parameterized Studio templates. Complex JSON UI reflection is not implemented in `Nova.App`. |
| **Chromium `postMessage` IPC** | Bidirectional IPC channels to custom Lively C# backend handlers. | **UNSUPPORTED** | Exposing arbitrary C# backend handlers to web pages introduces security sandbox vulnerabilities. |
| **Arbitrary Network Access** | Loading remote CDNs or external APIs via `fetch()` or `<script>`. | **BLOCKED BY DESIGN** | Navigation outside `https://nova.local` is denied to prevent telemetry leaks and unauthorized remote execution. |
| **Camera & Microphone Access**| Requesting webcam input for facial tracking wallpapers. | **BLOCKED BY DESIGN** | Permission requests are automatically denied via `COREWEBVIEW2_PERMISSION_STATE_DENY`. |

---

## 5. Verification Test Evidence

1. **Native Contract Test (`main_tests.cpp` - Test 8):**
   - Initializes `nova::WebEngine`.
   - Dispatches `SetProperty(L"glowIntensity", L"0.85")`.
   - Dispatches `SendAudioSpectrum(audioBands, 4)`.
   - Dispatches `SendNowPlaying(L"{\"title\":\"Starlight\",\"artist\":\"Muse\"}")`.
   - Tests soft budget throttling, `Pause()`, `Resume()`, and clean `Stop()`.
   - **Result: PASS**.

2. **Studio Package Tests (`StudioPackageTests.cs`):**
   - Validates template packaging for `audio-reactive.html`, `aurora-particles.html`, `model-viewer.html`, and `parallax.html`.
   - **Result: 4 / 4 PASSED**.
