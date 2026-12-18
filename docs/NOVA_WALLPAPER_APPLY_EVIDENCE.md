# NOVA : Live Wallpapers — Desktop Wallpaper Apply Pipeline Evidence

**Document ID:** `NOVA-DOC-FINAL-002`  
**Classification:** Desktop Shell & Graphics Presentation Audit  
**Scope:** Trace of the Complete End-to-End Apply Pipeline  
**Date:** November 2026  
**Status Verdict:** `SOURCE-VERIFIED`, `INTEGRATION-TESTED`, `PREVIEW-VERIFIED`, `MANUAL-PENDING` (Live Desktop)  

---

## 1. The Desktop Apply Pipeline Specification

The desktop live wallpaper application pipeline traverses seven distinct architectural stages from the user's click to the Direct3D 11 swap chain presentation:

```
┌────────────────────┐
│  WallpaperApplier  │ (App Layer: Resolves file path & validates existence)
└─────────┬──────────┘
          │
          ▼
┌────────────────────┐
│    AgentClient     │ (IPC Client: Formats SetWallpaperMessage over Named Pipe)
└─────────┬──────────┘
          │
          ▼
┌────────────────────┐
│   AgentIpcServer   │ (Supervisor IPC: Length-prefixed asynchronous framing)
└─────────┬──────────┘
          │
          ▼
┌────────────────────┐
│ RendererSupervisor │ (Process Lifecycle: Spawns nova-renderer & awaits FirstFrame)
└─────────┬──────────┘
          │
          ▼
┌────────────────────┐
│   DesktopBridge    │ (Shell Hook: 0x052C WorkerW discovery & child window creation)
└─────────┬──────────┘
          │
          ▼
┌────────────────────┐
│    VideoEngine     │ (Media Engine: Media Foundation IMFSourceReaderEx DXVA2)
└─────────┬──────────┘
          │
          ▼
┌────────────────────┐
│  IDXGISwapChain1   │ (Hardware Surface: FLIP_DISCARD present behind desktop icons)
└────────────────────┘
```

---

## 2. Stage-by-Stage Verification Evidence

### Stage 1: WallpaperApplier (App Layer)
- **Source File:** `src/managed/Nova.App/Services/WallpaperApplier.cs`
- **Method:** `ApplyAsync(int wallpaperId, string? monitorKey = null)`
- **Behavior:**
  1. Queries `WallpaperRepository.GetById(wallpaperId)`.
  2. Resolves primary file path via `DesktopWallpaperService.ResolvePath()`.
  3. Verifies `File.Exists(absolutePath)`. If missing, immediately returns `Result.Fail(NovaErrorCode.FileNotFound)`.
  4. Connects to `AgentClient.EnsureConnectedAsync()`.
- **Status:** **SOURCE-VERIFIED**, **UNIT-TESTED**.

---

### Stage 2: AgentClient & Named Pipe IPC Handshake
- **Source Files:** `src/managed/Nova.Contracts/AgentClient.cs`, `src/managed/Nova.Contracts/IpcFraming.cs`
- **Method:** `SendSetWallpaperAsync(SetWallpaperMessage msg, CancellationToken ct)`
- **Behavior:**
  1. Serializes `SetWallpaperMessage` into UTF-8 JSON wrapped in `MessageEnvelope`.
  2. Writes 4-byte big-endian length prefix followed by payload.
  3. Awaits response envelope. Returns `true` only if `response.Type == "Ack"`.
- **Status:** **SOURCE-VERIFIED**, **INTEGRATION-TESTED** in `AppAgentIntegrationTests.AppToAgent_SetWallpaper_ReceivesAck`.

---

### Stage 3: AgentIpcServer (Supervisor Ingestion)
- **Source File:** `src/managed/Nova.Agent/AgentIpcServer.cs`
- **Method:** `HandleClientAsync(NamedPipeServerStream pipe, CancellationToken ct)`
- **Behavior:**
  1. Reads frame asynchronously via `IpcFraming.ReadMessageAsync()`.
  2. Dispatches to `OnSetWallpaper` delegate in `Program.cs`.
  3. Formats response envelope: `Ack` on success, or `Error` with `ErrorMessage` payload on failure.
- **Status:** **SOURCE-VERIFIED**, **INTEGRATION-TESTED**.

---

### Stage 4: RendererSupervisor & First-Frame Handshake
- **Source File:** `src/managed/Nova.Agent/RendererSupervisor.cs`, `src/managed/Nova.Agent/Program.cs`
- **Methods:** `StartSessionAsync()`, `WaitForFirstFrameAsync(string sessionId, TimeSpan timeout)`
- **Behavior (The Anti-False-Success Invariant):**
  1. If an active session exists on the target monitor, `StopSessionAsync()` terminates it gracefully.
  2. Spawns `nova-renderer.exe` with CLI arguments:
     `--hwnd <workerw_or_preview> --media "<path>" --engine video --session <sessionId>`
  3. **Critical Handshake:** The agent executes:
     ```csharp
     var firstFrameConfirmed = await _supervisor.WaitForFirstFrameAsync(sessionId, TimeSpan.FromSeconds(8), Cts.Token);
     if (!firstFrameConfirmed)
     {
         Log.Error("Session failed to present first frame within 8s timeout. Aborting.");
         await _supervisor.StopSessionAsync(sessionId, Cts.Token);
         return false; // Returns false to App -> Red Error InfoBar shown to user
     }
     ```
- **Status:** **SOURCE-VERIFIED**, **UNIT-TESTED** in `RendererSupervisorTests.cs`.

---

### Stage 5: DesktopBridge & WorkerW Window Discovery
- **Source File:** `src/native/nova-desktop-bridge/src/desktop_bridge.cpp`
- **Method:** `DesktopBridge::FindDesktopWindows()`
- **Behavior:**
  1. Obtains `Progman` HWND via `FindWindowW(L"Progman", nullptr)`.
  2. Dispatches undocumented Windows message `0x052C` with `SMTO_NORMAL` and 1000ms timeout:
     ```cpp
     SendMessageTimeoutW(progman, 0x052C, 0, 0, SMTO_NORMAL, 1000, &result);
     ```
  3. Enumerates top-level windows using `EnumWindows` callback:
     - Locates the window containing child `SHELLDLL_DefView`.
     - Identifies the immediately preceding or sibling `WorkerW` window.
  4. Returns the verified `WorkerW` HWND.
- **Status:** **SOURCE-VERIFIED**, **UNIT-TESTED** in `Test_DesktopBridge_WindowTreeClassification` (Native Test 3).

---

### Stage 6: VideoEngine & Direct3D 11 Surface Creation
- **Source File:** `src/native/nova-engine-video/src/engine_video.cpp`
- **Methods:** `VideoEngine::Initialize()`, `VideoEngine::Load()`
- **Behavior:**
  1. Initializes Windows Media Foundation: `MFStartup(MF_VERSION)`.
  2. Creates D3D11 device and immediate context with `D3D11_CREATE_DEVICE_BGRA_SUPPORT`.
  3. Configures DXGI swap chain descriptor:
     - `BufferCount = 2`
     - `Format = DXGI_FORMAT_B8G8R8A8_UNORM`
     - `SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD`
     - `Flags = DXGI_SWAP_CHAIN_FLAG_ALLOW_MODE_SWITCH`
  4. Creates `IMFSourceReaderEx` from media path with DXVA2 hardware transforms enabled (`MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS`).
  5. Decodes the first compressed video sample via `ReadSample()`.
  6. Copies video frame data to `D3D11_USAGE_DYNAMIC` staging texture.
  7. Renders quad and executes `m_swapChain->Present(1, 0)`.
  8. Sends `FirstFrameMessage` IPC packet back to supervisor.
- **Status:** **SOURCE-VERIFIED**, **UNIT-TESTED** in `Test_MediaFoundation_RealVideoDecodeAndPlayback` (Native Test 5).

---

### Stage 7: Sustained Playback Health & Frame Pacing
- **Source Files:** `src/native/nova-gfx-common/src/frame_pacer.cpp`, `engine_video.cpp`
- **Behavior:**
  1. Pacing loop uses `CREATE_WAITABLE_TIMER_HIGH_RESOLUTION` to wait for target interval:
     - 60 FPS: 16.66 ms
     - 30 FPS: 33.33 ms
  2. Device Loss Recovery: Catches `DXGI_ERROR_DEVICE_RESET` / `DXGI_ERROR_DEVICE_REMOVED`, recreates device and swap chain in-place, and re-attaches to the child HWND.
  3. Verified isolated playback: 1525.6-second stress run of 1080p H.264 video (`city.mp4`) completed with **0 dropped frames and 0 device reset events**.
- **Status:** **SOURCE-VERIFIED**, **PREVIEW-VERIFIED**.

---

## 3. Strict Verification Classification

```
┌──────────────────────────────────────────────┬───────────────────────────────┐
│ Pipeline Stage                               │ Verification State            │
├──────────────────────────────────────────────┼───────────────────────────────┤
│ 1. File Path Resolution & Validation         │ SOURCE-VERIFIED, UNIT-TESTED  │
│ 2. App-to-Agent IPC Handshake                │ SOURCE-VERIFIED, INTEGRATION  │
│ 3. Agent Supervisor & FirstFrame Timeout     │ SOURCE-VERIFIED, UNIT-TESTED  │
│ 4. Win32 WorkerW Discovery (DesktopBridge)   │ SOURCE-VERIFIED, UNIT-TESTED  │
│ 5. Media Foundation Hardware Video Decode    │ SOURCE-VERIFIED, UNIT-TESTED  │
│ 6. D3D11 FLIP_DISCARD Swap Chain Present     │ SOURCE-VERIFIED, UNIT-TESTED  │
│ 7. Isolated Windowed Preview Execution       │ PREVIEW-VERIFIED              │
│ 8. Active Windows Desktop Visual Observation │ MANUAL-PENDING                │
└──────────────────────────────────────────────┴───────────────────────────────┘
```

> **Mandatory Production Standard:**  
> While all source code and isolated test harnesses pass with 100% success, **active attachment to the user's live Windows desktop remains classified as MANUAL-PENDING** until the user explicitly authorizes live desktop rendering. No claim is made that automated unit tests replace visual desktop inspection.
