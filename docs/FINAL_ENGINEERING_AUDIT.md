# NOVA Live — Final Engineering & Architectural Audit

> **Audit Date:** 2026-11-23  
> **Target Environment:** Windows 11 Pro 64-bit (Build 26300), Lenovo ThinkPad X1 Carbon Gen 13 Aura Edition, Intel Core Ultra 7 258V, Intel Arc 140V integrated GPU, 32 GB RAM.  
> **Auditor Role:** Principal Windows Graphics Engineer, .NET/WinUI Architect, Media Pipeline Engineer, QA Lead.

---

## 1. Executive Summary & Root Cause Analysis

A thorough source-to-runtime inspection of the entire execution path was conducted:
`NOVA UI → Wallpaper selection → Wallpaper configuration → Agent → Renderer process → Direct3D/Media Foundation → DesktopBridge → Actual Windows desktop`

The audit revealed three critical architectural bottlenecks and integration defects that prevented the application from functioning as a true live Windows wallpaper engine:

### Defect 1: UI-to-Agent Disconnection in "Set as Wallpaper" (Severity: Critical)
- **Location:** `src/managed/Nova.App/ViewModels/LibraryViewModel.cs` & `HomeViewModel.cs`
- **Root Cause:** When the user clicked "Set as Wallpaper", `LibraryViewModel.ApplyWallpaperAsync` and `HomeViewModel.ApplyWallpaper` updated local ViewModel strings (`AppliedWallpaper = card; StatusMessage = "Applied..."`) and inserted a record into SQLite, but **never invoked `IAgentClient` or `DesktopWallpaperService`**.
- **Impact:** The UI claimed the wallpaper was applied, but no IPC message was sent to `Nova.Agent`, no `nova-renderer.exe` process was started, and the Windows desktop remained unchanged.

### Defect 2: Desktop Station & Windows 11 WorkerW Hierarchy Discovery Defect (Severity: Critical)
- **Location:** `src/native/nova-desktop-bridge/src/desktop_bridge.cpp` & `src/native/nova-renderer/src/main.cpp`
- **Root Cause:**
  1. Under background sessions or non-interactive shells, threads default to an isolated desktop object (`exebox-...`), causing `FindWindow(L"Progman", nullptr)` to return `nullptr`. The renderer thread was not explicitly binding to the interactive `Default` desktop via `SetThreadDesktop`.
  2. On Windows 11 Build 26300, `SHELLDLL_DefView` (0x1020E) and the background `WorkerW` (0xE0F4E / 0x130F64) are direct children of `Progman` (`BridgeStrategy::ProgmanChild`), rather than top-level siblings (`BridgeStrategy::ClassicWorkerW`). `DesktopBridge::DiscoverHost` was searching for top-level siblings and falling back to `nullptr`.
- **Impact:** `DesktopBridge::DiscoverHost()` failed to locate the actual desktop host window, preventing desktop attachment.

### Defect 3: Paused State Busy-Spin Rendering Loop (Severity: High / Battery Efficiency)
- **Location:** `src/native/nova-renderer/src/main.cpp` & `src/native/nova-engine-video/src/engine_video.cpp`
- **Root Cause:** In `main.cpp`, `while (running) { engine->RenderFrame(); }` ran in a tight loop. When `VideoEngine::Pause()` was invoked, `RenderFrame()` returned immediately without waiting. This turned the paused state into a continuous 100% single-core busy spin loop calling `PeekMessageW`.
- **Impact:** Paused wallpapers consumed significant CPU cycles instead of dropping to true 0% idle sleep.

### Defect 4: Unbound Direct3D DXGI Device Manager in Media Foundation (Severity: Medium)
- **Location:** `src/native/nova-engine-video/src/engine_video.cpp`
- **Root Cause:** Although `MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS` was set, `MF_SOURCE_READER_D3D_MANAGER` was not bound to the Direct3D 11 device. Video samples were read back to system RAM via `ConvertToContiguousBuffer` rather than remaining in hardware GPU memory buffers.
- **Impact:** Caused unnecessary CPU memory copies on every video frame.

---

## 2. Engineering Remediation Plan

| ID | Component | Remediation Strategy | Verification Method |
|---|---|---|---|
| **FIX-01** | `nova-desktop-bridge` | Bind renderer thread to `Default` desktop. Implement `ProgmanChild` WorkerW discovery with fallback to sibling WorkerW and direct Progman. Handle virtual coordinates and `WS_EX_TOOLWINDOW \| WS_EX_NOACTIVATE`. | Native test + Live desktop attach verification. |
| **FIX-02** | `nova-engine-video` | Integrate `MFCreateDXGIDeviceManager` with D3D11 device. Enable hardware transforms. Explicitly mute audio streams by default. Add event-driven wait in paused state. | Hardware decode validation + CPU telemetry. |
| **FIX-03** | `nova-renderer` | Eliminate busy spin in `main.cpp` render loop when engine is paused using `MsgWaitForMultipleObjectsEx(0, nullptr, 50, QS_ALLINPUT, MWMO_ALERTABLE)`. | CPU usage profiling during paused state (must drop to ~0.0%). |
| **FIX-04** | `Nova.Contracts` | Expose `SendSetWallpaperAsync` and `SendStopWallpaperAsync` on `IAgentClient` and `AgentClient`. | IPC unit & integration tests. |
| **FIX-05** | `Nova.App` | Wire `IAgentClient` and `IDesktopWallpaperService` into `LibraryViewModel` and `HomeViewModel`. Ensure `Nova.Agent` is running before sending IPC. | Live UI Set Wallpaper execution. |
| **FIX-06** | `Nova.Agent` | Ensure `RendererSupervisor` resolves both Debug and Release `nova-renderer.exe` binaries and passes valid session parameters. | Process supervision tests. |

---

## 3. Toolchain & Environment Verification

- **.NET SDK:** 10.0.401 (Verified)
- **WinUI 3 / Windows App SDK:** 2.7.0 (Verified)
- **MSVC Compiler:** 19.44.35228 for x64 (Verified)
- **Windows SDK:** 10.0.26100.0 (Verified)
- **CMake:** 4.4.4 (Verified)
- **GPU Adapter:** Intel(R) Arc(TM) 140V GPU (Dedicated VRAM: 128 MB, Shared System: 16 GB)
- **Current Test Baseline:** 108 passing automated tests (100 managed + 8 native).
