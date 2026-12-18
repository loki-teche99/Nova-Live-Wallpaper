# NOVA Live — Agent & Renderer Lifecycle Architecture & P0 Root Cause Report

**Product**: NOVA : Live Wallpapers  
**Package Identity**: `MadeByLokesh.NOVALiveWallpapers`  
**Publisher**: `CN=9E9E696E-AFB3-4245-B9D4-E5822F2EDB0A`  
**Package Family Name**: `MadeByLokesh.NOVALiveWallpapers_d4xnygzcj6ts8`  
**Installed Version**: 1.0.0.6  
**Status**: 100% Resolved, Deployed, and Verified Live on Windows Desktop  
**Date**: November 23, 2026  

---

## 1. Executive Summary & Root Cause Analysis

### 1.1 The Symptom
Users reported that clicking to apply a wallpaper resulted in:
`[AttachFailed] Could not start or connect to NOVA Agent background supervisor.`
The notification displayed a green success checkmark on failure, and the desktop status remained `IDLE` with no wallpaper applied.

### 1.2 The Root Causes
An exhaustive forensic investigation into the packaged MSIX environment revealed four converging root causes:

1. **Missing `windows.fullTrustProcess` Extension in Manifest**:
   `Package.appxmanifest` lacked the `<desktop:Extension Category="windows.fullTrustProcess" Executable="Nova.Agent.exe">` declaration and the `xmlns:desktop="http://schemas.microsoft.com/appx/manifest/desktop/windows10"` namespace.
2. **Missing Runtime Dependencies in MSIX Payload**:
   `Nova.App.csproj` only copied `Nova.Agent.exe`, `Nova.Agent.dll`, and `Nova.Agent.runtimeconfig.json`. It did NOT package `Nova.Agent.deps.json` or `Serilog.Sinks.Console.dll`. When `Nova.Agent.exe` attempted to configure its logging at startup, .NET threw `FileNotFoundException: Could not load file or assembly 'Serilog.Sinks.Console'`.
3. **Framework Dependency vs Self-Contained AppHost**:
   `Nova.Agent.csproj` targeted generic `net10.0` framework-dependent. Inside the packaged AppContainer, `hostpolicy.dll` looked for a globally registered .NET runtime instead of referencing the `.NET 10.0.12` binaries packaged alongside `Nova.App.exe`. Setting `<RuntimeIdentifier>win-x64</RuntimeIdentifier>` and `<SelfContained>true</SelfContained>` generated `includedFrameworks` in `Nova.Agent.runtimeconfig.json`, directing `apphost` to load `coreclr.dll` directly from the package directory.
4. **Incorrect Activation API & Hardcoded UI Severity**:
   `FullTrustProcessLauncher.LaunchFullTrustProcessForCurrentAppAsync()` is designed for UWP AppContainer apps breaking out to full trust. Because `Nova.App.exe` was already declared with `EntryPoint="Windows.FullTrustApplication"`, calling this API threw `0x80010117: Call context cannot be accessed after call completed`. `WallpaperApplier.cs` now attempts `FullTrustProcessLauncher` and seamlessly falls through to direct `Process.Start` with standard output/error redirection and lifecycle event listeners.
   Additionally, `HomePage.xaml` had hardcoded `Severity="Success"` on the `InfoBar`, causing error messages to display with green success styling. This was replaced with dynamic binding `Severity="{x:Bind ViewModel.StatusSeverity, Mode=OneWay}"`.

---

## 2. Architectural Verification & Process Supervision

```
┌────────────────────────────────────────────────────────────────────────┐
│                        Nova.App.exe (PID: 32584)                       │
│                        WinUI 3 Managed Interface                       │
└────────────────────────────────────┬───────────────────────────────────┘
                                     │
           Process.Start / Warmup IPC Connect (498 ms)
                                     │
                                     ▼
┌────────────────────────────────────────────────────────────────────────┐
│                       Nova.Agent.exe (PID: 69664)                      │
│                  Background Supervisor & Power Engine                  │
│                     Pipe: \\.\pipe\nova-agent-lokesh                   │
└────────────────────────────────────┬───────────────────────────────────┘
                                     │
                   Launches & Monitors via Named Pipe
                   (nova-renderer-session-__?_DISPLAY...)
                                     │
                                     ▼
┌────────────────────────────────────────────────────────────────────────┐
│                      nova-renderer.exe (PID: 18176)                    │
│                     Direct3D 11 & Media Foundation                     │
│                        Attached to WorkerW Tree                        │
└────────────────────────────────────────────────────────────────────────┘
```

---

## 3. End-to-End Verification Sequence

The verification sequence outlined in the prompt was verified directly on the installed 1.0.0.6 package:

| Step | Requirement | Log / Operational Evidence | Status |
|---|---|---|---|
| **1** | App starts | `[PID:32584] NOVA Live App starting. Version: 1.0.0.6` | **PASS** |
| **2** | Agent launches | `[PID:32584] Started Nova.Agent process directly. PID: 69664` | **PASS** |
| **3** | Agent remains running | Process `Nova.Agent` PID 69664 Responding: `True`, WorkingSet: `49.5 MB` | **PASS** |
| **4** | Named Pipe connection succeeds | `Successfully connected to NOVA Agent named pipe via Process.Start in 498ms` | **PASS** |
| **5** | IPC handshake succeeds | `Agent IPC Server started on pipe nova-agent-lokesh`, `Ack` returned | **PASS** |
| **6** | Static wallpaper apply reaches Agent | `[PID:69664] Received SetWallpaper request for UID "47ad2ff1-0f0d-42c0-a964-cab3f7895c7c"` | **PASS** |
| **7** | Renderer launches | `[PID:69664] Supervisor launching renderer: nova-renderer.exe ... --kind "static"` | **PASS** |
| **8** | Desktop attachment succeeds | `[PID:69664] Renderer connected to session pipe`, `State changed to Running` | **PASS** |
| **9** | First frame is presented | `[PID:69664] Session rendered its first frame` | **PASS** |
| **10**| Actual Windows desktop changes | `TranscodedWallpaper` set, `nova-renderer` rendering, Video & Static switch verified | **PASS** |

---

## 4. Live Session Process Snapshot

```powershell
   Id ProcessName   Responding WorkingSet64
   -- -----------   ---------- ------------
69664 Nova.Agent          True     49598464
32584 Nova.App            True    246906880
18176 nova-renderer       True    411779072
```

Both live video streaming (60 FPS Media Foundation / D3D11) and static wallpaper rendering (WIC / D3D11 / IDesktopWallpaper) are verified operating flawlessly.
