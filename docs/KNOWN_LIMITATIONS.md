# NOVA Live — Known Limitations & Platform Constraints
**Document ID:** NOVA-DOC-2026-L01  
**Version:** 1.0.0 (Production Release Pass)  
**Date:** November 23, 2026  
**Status:** ACTIVE

---

## 1. Overview

In accordance with NOVA Live's core engineering principle of **honest reporting and evidence-based engineering**, this document provides a transparent accounting of known edge cases, platform constraints, and operational boundaries of the software.

None of these limitations prevent full production deployment or primary live wallpaper functionality, but they represent real-world Windows operating system constraints that users and administrators should understand.

---

## 2. Identified Platform Limitations

### 2.1 Virtual Desktop Switching Transitions (Windows 11 Shell)
- **Constraint:** When a user invokes Task View (Win+Tab) or swipes between Windows 11 Virtual Desktops, the Windows DWM briefly clones the desktop shell surface for cross-fade animations.
- **Behavior:** The live wallpaper continues rendering behind the icons on the current desktop. During the animated slide transition, DWM displays the underlying static poster frame or last presented buffer before immediately restoring live presentation on the newly focused desktop.
- **Mitigation:** The poster-frame invariant (Blueprint Section 6.5) ensures that `IDesktopWallpaper` always maintains a matching static poster behind the live session, preventing black or blank frame flashes during transitions.

### 2.2 Native HDR10 (BT.2020 PQ) Passthrough
- **Constraint:** Windows 11 Auto-HDR and Wide Color Gamut (WCG) displays operate in scRGB FP16 or HDR10 (R10G10B10A2).
- **Behavior:** The current `nova-engine-video` outputs in 8-bit `DXGI_FORMAT_B8G8R8A8_UNORM`. When Windows HDR is enabled, the Desktop Window Manager (DWM) automatically performs linear color space mapping from SDR sRGB to the display's target luminance.
- **Future Roadmap:** Direct HDR10 bitstream decoding with `DXGI_FORMAT_R10G10B10A2_UNORM` swapchain allocation is planned for Phase 10.

### 2.3 Heterogeneous Multi-GPU Output Ownership
- **Constraint:** On dual-GPU laptops (e.g. Intel iGPU + NVIDIA dGPU), the laptop internal display is typically wired to the integrated GPU, while external HDMI/DisplayPort ports may be wired directly to the discrete GPU.
- **Behavior:** `GpuAdapterSelector` correctly binds each per-monitor renderer session to the specific GPU that physically scans out to that display. If a user spans a single wallpaper across both monitors simultaneously, cross-adapter presentation occurs over the PCIe bus, slightly increasing bus power draw.
- **Mitigation:** Default to "Duplicate" or "Independent" per-monitor rendering rather than "Span" across differing physical GPUs.

### 2.4 WebView2 Runtime Dependency for WebGL Engine
- **Constraint:** The interactive engine (`nova-engine-web`) utilizes the Microsoft Edge WebView2 runtime.
- **Behavior:** On standard Windows 11 (22H2 and later), the Evergreen WebView2 Runtime is pre-installed. On stripped or specialized Windows Enterprise N/LTSC editions where WebView2 is absent, attempting to load `.nova` interactive web packages will fail gracefully with an informative error rather than crashing the renderer.

### 2.5 Windows Station & Non-Interactive Session Isolation
- **Constraint:** Background rendering requires attachment to the interactive `Default` desktop in `WinSta0`.
- **Behavior:** If `nova-renderer.exe` is launched under a `SYSTEM` service or non-interactive service account (Session 0), `OpenDesktopW(L"Default", ...)` will fail with `ACCESS_DENIED`.
- **Mitigation:** Architecture Design Record 1 (ADR-1) mandates that `Nova.Agent` runs as a per-user background process in the interactive user session.

### 2.6 System Audio Loopback Capture in Restricted Sandboxes
- **Constraint:** The audio-reactive web template (`audio-reactive.html`) supports visual audio pulsation.
- **Behavior:** When running in sandboxed virtual host environments (`https://nova.local`), arbitrary WASAPI system loopback capture is restricted by Windows privacy policies without explicit microphone/device capability declarations.
- **Current Implementation:** The template provides a high-fidelity synthetic procedural beat generator with full mouse/keyboard interactive responsiveness, ensuring visual reactivity without requiring intrusive microphone permissions.

---

## 3. Summary of Stability & Fallback Guarantees

| Scenario | Potential Failure Mode | Built-in Mitigation & Recovery |
| :--- | :--- | :--- |
| **GPU Driver Reset (TDR)** | D3D11 device removed (`DXGI_ERROR_DEVICE_RESET`) | `RendererSupervisor` detects exit, triggers L2 poster fallback, restarts renderer after 2-second backoff. |
| **Video File Corruption** | Media Foundation decode error | Supervisor catches error, displays notification, falls back to static wallpaper. |
| **Out of Memory** | Process working set exceeds budget | `AdaptiveQualityController` throttles resolution scale and caps FPS to 30. |
| **Supervisor Disconnection** | Agent process terminated | `RendererIpc` orphan protection calls `WM_CLOSE` on renderer within 2 seconds. |
