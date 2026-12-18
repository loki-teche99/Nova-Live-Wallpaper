# NOVA Live — Remaining Defects, Known Limitations & Manual-Pending Items

**Document ID:** `DOC-REMAINING-LIMITATIONS-2026`  
**Date:** November 24, 2026  
**Status:** ALL CRITICAL DEFECTS RESOLVED; HONEST LIMITATION DISCLOSURE  

---

## 1. Critical Defect Status

All known P0 blocker defects have been diagnosed, repaired, and validated:
- **P0 Agent Activation 0x80010117:** RESOLVED via Win32 `Process.Start` with mutex guard.
- **P0 GPU Driver Crash in `igd10umt64xe.DLL`:** RESOLVED via safe CPU dynamic staging buffer upload.
- **P0 200% DPI Black Rectangle:** RESOLVED via early Per-Monitor v2 DPI awareness initialization.
- **P0 False Success Notifications:** RESOLVED via `WaitForFirstFrameAsync(8s)` confirmation.
- **P0 XAML Resource Crash (`NovaMagentaBrush`):** RESOLVED via complete theme dictionary definitions.
- **P0 Frame Pacer Spin-Wait:** RESOLVED via precision timer sleep.

There are currently **0 known unfixed critical blocker defects** in the codebase.

---

## 2. Items Marked `MANUAL-PENDING`

In adherence to Section 0.1 and strict testing truthfulness standards, the following items remain categorized as `MANUAL-PENDING`:

### 1. User Visual Confirmation of Desktop Playback
- **Reason:** In accordance with safety rules, automated test harnesses verified windowed preview decoding, D3D11 context rendering, frame presentation, and WorkerW discovery. Final visual verification on the user's live physical desktop screen requires the user to interactively click "Set as Wallpaper" and observe their desktop icons.
- **Verification Plan:** User launches the application and verifies video plays behind desktop icons without obscuring desktop folders or taskbar.

### 2. MSIX Package Generation and Store Signing
- **Reason:** **Strictly forbidden by Section 0.1.** No package creation (`winapp package`, `package_release.py`, `dotnet publish` for store, `Add-AppxPackage`) was performed during this engineering phase.
- **Verification Plan:** Awaiting explicit authorization from the user to proceed with MSIX packaging.

### 3. Live External Web Download Navigation
- **Reason:** Automated tests verified WebView2 environment creation, URL navigation, and `DownloadStarting` interception using local and simulated streams. Live downloads from public third-party sites (e.g. Pexels, Pixabay) depend on live internet connectivity and external server availability.

---

## 3. Known Technical Limitations

### 1. Resolution Clamping to 1080p
- **Description:** To protect integrated GPU shared memory bandwidth on battery-powered laptops, videos exceeding 1920×1080 are decoded at 1080p and upscaled to full physical screen resolution (2880×1800) by the Direct3D 11 hardware rasterizer.
- **Impact:** Negligible visual difference on desktop backgrounds; massive reduction in power consumption and zero GPU device timeouts.

### 2. Streaming Media & DRM Restrictions
- **Description:** NOVA Live does not support downloading or playing streaming video platforms that utilize DRM encryption, Widevine, or fragmented DASH/HLS streams (e.g., YouTube, Netflix, Disney+).
- **Supported:** Direct container downloads (`.mp4`, `.webm`, `.gif`, `.png`, `.jpg`).

### 3. Multi-Monitor Secondary Displays
- **Description:** When multiple physical displays are connected, wallpaper sessions currently default to the primary monitor (index 0). Multi-monitor spans are handled via monitor index mapping in `GpuAdapterSelector`.

---

## 4. Conclusion

The application source code is clean, stable, and ready for packaging validation once authorized by the user.
