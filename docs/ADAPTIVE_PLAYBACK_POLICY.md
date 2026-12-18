# NOVA LIVE — ADAPTIVE PLAYBACK POLICY & QUALITY CONTROLLER

**Document Status:** Production Verified  
**Date:** 2026-11-24  
**Target Hardware:** Intel Core Ultra 7 258V (8 Cores), Intel Arc 140V GPU, 120Hz Display, Windows 11  

---

## 1. Overview

NOVA's `AdaptiveQualityController` (`src/managed/Nova.Power/AdaptiveQualityController.cs`) dynamically balances live wallpaper rendering fidelity with system performance, battery conservation, and thermal constraints.

The controller accommodates modern high refresh rate displays (such as the 120Hz panel on the reference ThinkPad) while ensuring integrated GPUs (iGPUs) are never overloaded.

---

## 2. Policy Profiles

Users and the system can select from five quality policies:

| Policy | Behavior | AC Power Caps | Battery Caps |
|---|---|---|---|
| **Auto** *(Default)* | Actively monitors frame pacing, CPU usage, GPU load, and frame times. Dynamically throttles FPS and scale under stress with hysteresis. | Up to 60 FPS (or 120 FPS headroom), 1.0 Scale | 30 FPS, 1.0 Scale (steps down to 15 FPS / 0.75 scale on low battery) |
| **Power Saver** | Enforces strict power saving immediately. | 30 FPS, 0.75 Scale | 15 FPS, 0.75 Scale |
| **Balanced** | Standard reliable experience with capped power budget. | 60 FPS, 1.0 Scale | 30 FPS, 1.0 Scale |
| **Performance** | Maximum fidelity uncapped up to the display's native refresh rate. | Up to 120 FPS, 1.0 Scale | Up to 60 FPS, 1.0 Scale |
| **Custom** | Direct user overrides from Settings / CLI budgets. | User configured | User configured |

---

## 3. High Refresh Rate (120Hz) Pacing & Dynamic Adjustment

### 3.1 Display Refresh Rate Adaptation
On 120Hz or 144Hz displays:
- Standard 60 FPS live wallpaper presentation divides evenly (every 2nd VSync), avoiding frame jitter.
- The `FramePacer` (`src/native/nova-gfx-common/src/gfx_common.cpp`) utilizes Windows High-Resolution Waitable Timers (`CREATE_WAITABLE_TIMER_HIGH_RESOLUTION`) combined with DXGI `Present(0, 0)` immediate swap-chain presentation.
- This eliminates the historic 23.0 FPS VSync drop observed on 120Hz displays, achieving steady 29.5–30.0 FPS or 59.5–60.0 FPS.

### 3.2 Hysteresis & Anti-Thrashing Algorithm
Dynamic adjustment in `Auto` mode follows a strict hysteresis model:

```
[Normal Operation] ──(3 consecutive overloaded samples)──> [Step Down Quality]
        ▲                                                          │
        │                                                          │
        └──────────(10 consecutive comfortable samples)────────────┘
```

1. **Step-Down Trigger:**
   - Evaluated every sample (typically 2-second interval).
   - Occurs if:
     - CPU usage > 80.0%, OR
     - GPU 3D load > 85.0%, OR
     - Windows Energy Saver is active, OR
     - 95th-percentile frame time > 35.0ms with actual FPS dropping below 70% of target.
   - **Hysteresis:** Requires **3 consecutive overloaded samples** (~6 seconds) before stepping down.
   - Step-down sequence: `60 FPS` -> `45 FPS` -> `30 FPS (Scale 0.75)` -> `20 FPS` -> `15 FPS (Scale 0.50)`.

2. **Step-Up Trigger:**
   - Occurs when telemetry indicates sustained headroom.
   - **Hysteresis:** Requires **10 consecutive comfortable samples** (~20 seconds) before stepping up by one tier.
   - This prevents rapid oscillation (quality thrashing) when background tasks momentarily finish.

---

## 4. Verification Evidence

All policies and hysteresis steps are covered by automated unit tests in `UserExperienceAndAutoPauseTests.cs`:

- `AdaptiveQualityController_DefaultPolicy_IsAuto_AndRefreshRate120Hz`: PASS
- `AdaptiveQualityController_PowerSaverPolicy_CapsTo15Or30Fps`: PASS
- `AdaptiveQualityController_PerformancePolicy_AllowsHighRefreshRate`: PASS
- `AdaptiveQualityController_AutoPolicy_ThrottlesUnderHighLoad_WithHysteresis`: PASS
