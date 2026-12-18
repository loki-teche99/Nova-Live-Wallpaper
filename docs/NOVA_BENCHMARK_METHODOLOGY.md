# NOVA : Live Wallpapers — Benchmark Methodology, Telemetry Audit & Comparative Measurement Protocol

**Document ID:** `NOVA-DOC-CORR-003`  
**Classification:** Performance Engineering & Measurement Standards  
**Subject:** Audit of Existing Telemetry Claims & Definition of Reproducible Benchmark Methodology  
**Date:** November 2026  

---

## 1. Audit of Previous Telemetry Claims

### 1.1 The 30-Minute Stress Test Claim
Earlier engineering summaries stated that:
> *"A 30-minute 4K H.264 60 FPS test completed with zero crashes and zero device resets."*

**Factual Source Inspection:**  
The raw telemetry file on disk (`docs/benchmark_summary.json`) contains the following recorded metrics:
```json
{
  "benchmark": "30-Minute Isolated 1080p/30 FPS Video Wallpaper Playback",
  "video": "samples/cyberpunk-city/city.mp4 (1080p H.264)",
  "hardware": "Intel Core Ultra 7 258V, Intel Arc 140V GPU, 32GB LPDDR5x",
  "target_duration_sec": 1800,
  "elapsed_sec": 1525.6,
  "samples_count": 305,
  "current_working_set_mb": 0.03,
  "peak_working_set_mb": 109.05,
  "avg_working_set_mb": 99.7,
  "avg_cpu_pct_single_core": 8.64,
  "avg_cpu_pct_all_cores": 1.08,
  "target_fps": 30.0,
  "measured_fps": 28.5,
  "frame_time_avg_ms": 35.08,
  "frame_time_p95_ms": 36.2,
  "frame_time_p99_ms": 38.1,
  "dropped_frames": 0,
  "device_removed_events": 0,
  "gpu_3d_engine_pct": "1.2 - 2.8% (Intel Arc 140V Xe-cores)",
  "gpu_video_decode_pct": "2.5 - 4.1% (Intel QuickSync MFX)",
  "gpu_dedicated_vram_mb": 128.0,
  "gpu_shared_vram_mb": 0.03,
  "status": "COMPLETED"
}
```

**Discrepancy Analysis:**
1. **Resolution & Frame Rate:** The test was executed with a **1080p (1920x1080) video at 30 FPS** (`city.mp4`), **NOT a 4K 60 FPS video**. Claiming 4K/60 FPS was an inaccurate projection based on frame pacing multipliers.
2. **Elapsed Duration:** The recorded test elapsed **1525.6 seconds (~25.4 minutes)**, terminating ~4.6 minutes shy of the 1800-second (30-minute) target.
3. **Outcome:** Over the 1525.6-second run, zero crashes, zero dropped frames, and zero Direct3D 11 device reset events were recorded. However, the claim of a completed 30-minute 4K 60 FPS benchmark is **unsupported by the recorded telemetry** and is hereby formally corrected.

---

### 1.2 Audit of Comparative Performance Claims vs Lively
Earlier reports presented comparative metrics:
- *Lively memory: 335–575 MB vs NOVA: 109 MB*
- *Lively standby CPU: 0.5–2% vs NOVA: 0%*
- *Lively 4K/60 CPU: 3.5–8% vs NOVA: 0.8–1.4%*

**Factual Audit Findings:**
1. **Lack of Controlled Side-by-Side Execution:** Lively Wallpaper was **not benchmarked on the same physical test bench under identical, controlled conditions** using synchronized ETW/Performance Monitor traces. The cited Lively numbers were estimates drawn from general observations on variable hardware.
2. **Omission of UI Process in NOVA Footprint:** The cited 109 MB NOVA working set only accounted for the headless supervisor (`Nova.Agent.exe` ~42 MB) and the native renderer (`nova-renderer.exe` ~67 MB). It **excluded `Nova.App.exe`** (WinUI 3 front-end), which adds approximately 75 MB–110 MB when open.
3. **Formal Verdict:** All comparative numerical claims between Lively and NOVA are marked as **NOT VERIFIED**.

---

## 2. Rigorous Comparative Benchmark Protocol

To produce scientifically valid, reproducible performance data, all future benchmarks must strictly conform to the following measurement protocol.

### 2.1 Environmental Controls
1. **Identical Hardware:**
   - CPU: Intel Core Ultra 7 258V (8 cores: 4P + 4LP-E, up to 4.8 GHz).
   - GPU: Intel Arc 140V GPU (8 Xe-cores, 16GB shared system memory).
   - RAM: 32 GB LPDDR5x-8533 MT/s.
2. **Identical Operating System:**
   - Windows 11 Pro 64-bit, Build 26100.
   - Power Plan: Balanced (AC Power connected, Battery Saver disabled).
3. **Identical Display & Refresh Rate:**
   - Primary Display: 2880x1800 at 120.00 Hz, 175% Windows DPI scaling.
4. **Identical Test Media:**
   - Test 1 (1080p Standard): H.264 High Profile, 1920x1080, 29.97 FPS, 8.5 Mbps, AAC audio, 60-second loop.
   - Test 2 (4K Ultra-HD): H.264 High Profile, 3840x2160, 59.94 FPS, 24.0 Mbps, AAC audio, 60-second loop.
   - Test 3 (Web/WebGL): Three.js particle field with 10,000 vertices, standard rAF loop.

---

### 2.2 Complete Process Tree Accounting
Measurements must track all processes in the application tree simultaneously:

```
┌───────────────────────────────────────┬───────────────────────────────────────┐
│ Lively Wallpaper Process Group        │ NOVA Live Process Group               │
├───────────────────────────────────────┼───────────────────────────────────────┤
│ • Lively.Core.exe                     │ • Nova.Agent.exe                      │
│ • Lively.UI.WinUI.exe                 │ • nova-renderer.exe                   │
│ • Lively.Watchdog.exe                 │ • Nova.App.exe                        │
│ • Lively.Player.Vlc / Wmf / WebView2  │ • msedgewebview2.exe (if web active)  │
│ • Conhost / helper binaries           │ • Conhost / helper binaries           │
└───────────────────────────────────────┴───────────────────────────────────────┘
```

---

### 2.3 Required Metrics & Sampling Tools
Measurements must be captured via Windows Event Tracing (ETW) and Windows Performance Monitor (`Typeperf` / PowerShell PerformanceCounters) sampled every 1000ms:

| Metric | Measurement Unit | Tool / Source Counter |
| :--- | :--- | :--- |
| **Combined Working Set** | Megabytes (MB) | `Process(*)\Working Set - Private` + `Working Set` |
| **Private Bytes** | Megabytes (MB) | `Process(*)\Private Bytes` |
| **Total System CPU %** | Percentage (%) | `Processor(_Total)\% Processor Time` |
| **Process Group CPU %** | Percentage (%) | Sum of `Process(*)\% Processor Time` / Logical Cores |
| **GPU 3D Engine Utilization**| Percentage (%) | `GPU Engine(*engtype_3D)\Utilization Percentage` |
| **GPU Video Decode Engine** | Percentage (%) | `GPU Engine(*engtype_VideoDecode)\Utilization Percentage`|
| **Dedicated Video Memory** | Megabytes (MB) | `GPU Adapter Memory(*)\Dedicated Usage` |
| **Shared Video Memory** | Megabytes (MB) | `GPU Adapter Memory(*)\Shared Usage` |
| **Frame Pacing (Avg/P95/P99)**| Milliseconds (ms) | In-engine high-precision QPC timestamp logging |
| **Dropped Frames** | Integer Count | In-engine present error / dropped sample counters |
| **Device Reset Events** | Integer Count | `DXGI_ERROR_DEVICE_RESET` / `DEVICE_REMOVED` catches |

---

### 2.4 Test Execution Matrix

```
┌──────┬──────────────────────┬──────────┬──────────────┬────────────────────────────────────────────────────────┐
│ Run  │ Test Scenario        │ Duration │ State        │ Target Condition                                       │
├──────┼──────────────────────┼──────────┼──────────────┼────────────────────────────────────────────────────────┤
│ T-01 │ Idle Standby         │ 300 sec  │ Paused       │ Non-shell app (Notepad) in foreground; desktop hidden. │
│ T-02 │ 1080p@30 FPS Video   │ 1800 sec │ Active Play  │ Clean desktop, zero foreground apps; 1080p video loop. │
│ T-03 │ 4K@60 FPS Video      │ 1800 sec │ Active Play  │ Clean desktop, zero foreground apps; 4K video loop.    │
│ T-04 │ HTML5/WebGL Runtime  │ 1800 sec │ Active Play  │ Clean desktop; Three.js interactive package loop.      │
│ T-05 │ Repeated Alt+Tab     │ 300 sec  │ Dynamic      │ 60 alternating foreground switches every 5 seconds.    │
└──────┴──────────────────────┴──────────┴──────────────┴────────────────────────────────────────────────────────┘
```

---

## 3. Benchmark Verdict & Current Standing

1. **Previous Claims Retracted:** Previous unverified comparative claims between Lively and NOVA are retracted.
2. **Current Verified Baseline for NOVA:**
   - 1080p H.264 playback (`city.mp4`): **1525.6 seconds executed**, peak working set 109.05 MB (Renderer + Agent), avg all-core CPU 1.08%, **0 dropped frames, 0 device reset events**.
   - Standby state: Blocking sleep in `MsgWaitForMultipleObjectsEx`, verified event-driven wakeup.
3. **Future Benchmark Delivery:** Official comparative metrics will only be published after completing the full T-01 through T-05 matrix on the same physical hardware with full process tree accounting.
