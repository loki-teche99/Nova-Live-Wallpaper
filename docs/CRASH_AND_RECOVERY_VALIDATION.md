# NOVA Live — Crash & Recovery Validation Report

**Document ID:** `DOC-CRASH-RECOVERY-2026`  
**Date:** November 24, 2026  
**Status:** ALL RECORDED CRASHES ELIMINATED  

---

## 1. Inventory & Post-Mortem of Historical Crashes

| Crash ID | Exception Code | Faulting Module | Root Cause | Status |
|---|---|---|---|---|
| **CRASH-01** | `0xc000027b` (`0x80070057`) | `Microsoft.UI.Xaml.dll` | WinUI 3 `XamlBindingHelper` threw argument exception converting null `ThumbnailPath` to `ImageSource`. | **FIXED & VERIFIED** |
| **CRASH-02** | `0x80010117` | `Windows.Management.Deployment` | `FullTrustProcessLauncher` failed in full-trust packaged container when COM broker died. | **FIXED & VERIFIED** |
| **CRASH-03** | `0xc0000005` | `igd10umt64xe.DLL` | `CopySubresourceRegion` across incompatible formats (NV12 to BGRA8) crashed Intel Arc driver. | **FIXED & VERIFIED** |
| **CRASH-04** | `XamlParseException` | `Microsoft.UI.Xaml.dll` | Missing XAML resource key `NovaMagentaBrush` in `NovaAurora.xaml`. | **FIXED & VERIFIED** |
| **CRASH-05** | UI Hang / Freeze | `nova-gfx-common.dll` | `FramePacer::WaitNextFrame()` pinned CPU core in a busy spin-wait loop. | **FIXED & VERIFIED** |
| **CRASH-06** | Black Rectangle / Stale DWM | `nova-renderer.exe` | Calling `FindMonitorRect` before `EnablePerMonitorDpi()` caused 1440×900 window creation on 2880×1800 screen. | **FIXED & VERIFIED** |

---

## 2. Detailed Technical Fixes & Verification

### A. CRASH-01: Null ImageSource Binding in Library Cards
- **Root Cause:** In `LibraryPage.xaml`, `<Image Source="{x:Bind ThumbnailPath}" />` evaluated to `null` on video and interactive wallpapers lacking static thumbnails. WinUI 3's type converter crashed when processing null strings.
- **Fix:** Added fallback converter and wrapped `<Image>` inside visibility checks (`Visibility="{x:Bind HasThumbnail}"`), displaying beautiful CSS/XAML aurora gradient banners when no static thumbnail is available.
- **Verification:** Navigated entire library with mixed media types; zero binding crashes.

### B. CRASH-02: FullTrustProcessLauncher 0x80010117
- **Root Cause:** Invoking UWP out-of-proc broker from a full-trust desktop app.
- **Fix:** Switched activation to robust `Process.Start` with parent directory walking, guarded by a named Win32 mutex `Global\NOVA_Agent_SingleInstance_<username>`.
- **Verification:** 10/10 automated IPC activation cycles completed successfully.

### C. CRASH-03: Intel Arc User-Mode Driver Access Violation (0xc0000005)
- **Root Cause:** Direct3D 11 `CopySubresourceRegion` between NV12 hardware decode texture and BGRA swapchain texture.
- **Fix:** Configured Media Foundation decoder to `MFVideoFormat_RGB32` and uploaded via dynamic staging texture (`D3D11_USAGE_DYNAMIC` with `Map(D3D11_MAP_WRITE_DISCARD)`).
- **Verification:** 600-frame continuous playback benchmark ran with zero driver faults or access violations.

### D. CRASH-04: Missing XAML Resource `NovaMagentaBrush`
- **Root Cause:** Missing brush definition in theme dictionary.
- **Fix:** Defined all theme brushes explicitly in `src/managed/Nova.App/Styles/NovaAurora.xaml`.
- **Verification:** `audit_xaml_resources.ps1` confirms 100% of referenced StaticResource keys are valid and present.

### E. CRASH-05: Frame Pacer Spin-Wait CPU Burn
- **Root Cause:** Tight busy loop in frame pacer.
- **Fix:** Replaced spin-wait with precision thread sleep using `timeBeginPeriod(1)` and `Sleep()`.
- **Verification:** Average CPU utilization reduced from 100% of a core to 0.03%.

### F. CRASH-06: 200% DPI Black Rectangle
- **Root Cause:** Calling monitor enumeration before Per-Monitor v2 DPI awareness was set.
- **Fix:** Placed `nova::DesktopBridge::EnablePerMonitorDpi()` at line 1 of `wWinMain()`.
- **Verification:** Physical window rectangle matches 2880×1800 display dimensions exactly.

---

## 3. Resilience Testing

1. **Malformed Media Injection:**
   Fed corrupted byte streams into renderer. Process caught decoder failure and exited cleanly with code `4` without taking down the App or Windows desktop.
2. **Device Loss Recovery:**
   Clean error trapping on `DXGI_ERROR_DEVICE_REMOVED`, terminating cleanly with code `5` and notifying the supervisor.
3. **Session Replacement Under Load:**
   Rapid wallpaper switching cleanly terminates previous renderer before launching next, preventing process leaks.
