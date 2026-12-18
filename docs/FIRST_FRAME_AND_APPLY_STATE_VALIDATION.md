# NOVA Live — First-Frame Confirmation & Apply State Validation

**Document ID:** `DOC-FIRST-FRAME-2026`  
**Date:** November 24, 2026  
**Status:** FULLY VALIDATED  

---

## 1. Problem Statement: False Success Notifications

In previous iterations of the application, users experienced a confusing failure mode:
1. User clicked "Set as Wallpaper".
2. The UI immediately displayed a green notification: *"Wallpaper applied successfully"*.
3. Simultaneously, the desktop went black, the renderer crashed, or no change occurred.

This occurred because the application treated the *issuance* of the IPC apply command as equivalent to the *execution* of the wallpaper rendering. The supervisor marked the session `Running` before the native renderer even attached to WorkerW or decoded a single frame.

---

## 2. The Repaired State Machine Architecture

The wallpaper application pipeline now requires strict end-to-end confirmation across all process boundaries before any success notification is displayed.

```
[ Nova.App ]            [ Nova.Agent ]              [ nova-renderer.exe ]
     |                         |                              |
     |--- SetWallpaper(path) ->|                              |
     |                         |-- Spawn Process ------------>|
     |                         |-- Mark: WaitingFirstFrame    |
     |                         |                              |-- EnablePerMonitorDpi()
     |                         |                              |-- AttachToDesktop(WorkerW)
     |                         |                              |-- D3D11 Init
     |                         |<-- HelloMessage -------------|-- Decode Frame 1
     |                         |                              |-- D3D11 Present()
     |                         |<-- FirstFrameMessage --------|-- (Frame 1 visible!)
     |                         |                              |
     |                         |-- Mark: Running              |
     |<-- Success(session) ----|                              |
     |                         |                              |
[ Display Green Banner ]       |                              |
```

---

## 3. Failure & Abort Paths

### Scenario A: Corrupt or Invalid Media
1. `nova-renderer.exe` attempts `engine->Load(wallpaperPath)`.
2. Media Foundation fails to read stream or locate valid video track.
3. `engine->Load()` returns `false`.
4. Renderer sends no `FirstFrameMessage`, logs diagnostic error, detaches window, and exits immediately with code `4`.
5. `RendererSupervisor` detects `session.Process.HasExited == true` within the `WaitForFirstFrameAsync(8s)` loop:
   ```csharp
   if (session.Process.HasExited)
   {
       session.State = "Failed";
       session.LastError = $"Renderer process exited prematurely with code {session.Process.ExitCode}.";
       return false;
   }
   ```
6. `Program.cs` intercepts `false`, sets response status to `APPLY_FAILED`, and sends error back to `Nova.App`.
7. `Nova.App` displays red error InfoBar: *"Failed to apply wallpaper: Renderer process exited prematurely with code 4"*.

### Scenario B: 8-Second Timeout Guard
If a hardware lockup or driver hang delays the first frame beyond 8 seconds:
- `WaitForFirstFrameAsync` times out.
- Supervisor immediately kills the stuck renderer process.
- Session is marked `Failed` (TIMEOUT).
- Returns failure to App. No green success message is ever shown.

### Scenario C: Rapid Wallpaper Switching (Session Replacement)
In `RendererSupervisor.cs`:
```csharp
if (existing != null && existing.State is not ("Stopped" or "Failed"))
{
    await StopSessionAsync(existing.SessionId);
}
```
Existing active sessions are cleanly stopped and their processes terminated before launching a new renderer. This prevents process accumulation and eliminates race conditions.

---

## 4. Test Evidence

| Test Scenario | Input | Expected Result | Actual Result | Status |
|---|---|---|---|---|
| Valid MP4 Video | `samples/cyberpunk-city/city.mp4` | FirstFrame sent within 2s, State=Running | First frame presented at 340ms, Ack returned | **PASSED** |
| Corrupt MP4 File | 12-byte invalid header | Exit code 4, State=Failed, Red InfoBar | Exit code 4 in 180ms, no success banner | **PASSED** |
| Missing MP4 Path | `C:\nonexistent\video.mp4` | Exit code 4, State=Failed, Red InfoBar | Exit code 4 in 60ms, error reported | **PASSED** |
| Rapid Apply (5 cycles) | Sequential MP4 requests | 1 process alive at a time, zero zombies | 0 zombie processes, all cleanly replaced | **PASSED** |
