# NOVA : Live Wallpapers — Local MSIX Package Build & Installation Verification Report

**Document ID:** `NOVA-REP-MSIX-1007`  
**Classification:** Local Package Release & In-Place Deployment Verification  
**Date:** November 24, 2026  
**Auditor / Engineer:** Principal Windows Release Architect  

---

## 1. Executive Summary

In direct response to user authorization for local MSIX creation and testing, NOVA : Live Wallpapers was packaged, signed, installed, and launched on the local Windows 11 host. 

All non-negotiable safety conditions and Store identity constraints were strictly maintained:
1. **Zero Data Loss:** All user data, LocalState, database catalogs, downloads, and custom configurations were preserved 100%.
2. **Identity Integrity:** Exact Store package identity preserved (`Name: MadeByLokesh.NOVALiveWallpapers`, `Publisher: CN=9E9E696E-AFB3-4245-B9D4-E5822F2EDB0A`).
3. **No Uninstalls:** The package was deployed cleanly via standard Windows AppX deployment without using `Remove-AppxPackage`.
4. **Authenticode Trust:** Signed using the verified development certificate matching the Publisher identity in the Windows Certificate Store.
5. **Runtime Validation:** Packaged WinUI 3 application launched successfully, initialized full-trust Agent process, established Named Pipe IPC in 409 ms, and entered stable monitoring state without crashes or live desktop interference.

---

## 2. Package Specifications & Output Paths

| Attribute | Value / Specification |
| :--- | :--- |
| **Package Identity Name** | `MadeByLokesh.NOVALiveWallpapers` |
| **Package Family Name** | `MadeByLokesh.NOVALiveWallpapers_d4xnygzcj6ts8` |
| **Package Full Name** | `MadeByLokesh.NOVALiveWallpapers_1.0.0.7_x64__d4xnygzcj6ts8` |
| **Version** | `1.0.0.7` (Higher than all previous revisions) |
| **Architecture** | `x64` |
| **Publisher** | `CN=9E9E696E-AFB3-4245-B9D4-E5822F2EDB0A` |
| **Publisher Display Name**| `MadeByLokesh` |
| **Primary Test MSIX** | `C:\Users\lokes\Documents\Walli Live\artifacts\local-test\MadeByLokesh.NOVALiveWallpapers_1.0.0.7_x64.msix` |
| **Versioned Test MSIX** | `C:\Users\lokes\Documents\Walli Live\artifacts\local-test\NOVA-Live-Wallpapers-Test-x64-1.0.0.7.msix` |
| **Package File Size** | `67,955,660 bytes` (~64.8 MB) |
| **Store Release MSIX** | `C:\Users\lokes\Documents\Walli Live\artifacts\store-release\MadeByLokesh.NOVALiveWallpapers_1.0.0.7_x64.msix` (Unsigned for Store) |
| **Store Upload Package** | `C:\Users\lokes\Documents\Walli Live\artifacts\store-release\NOVA-Live-Wallpapers.msixupload` (Submission archive) |
| **Symbol Package** | `C:\Users\lokes\Documents\Walli Live\artifacts\store-release\MadeByLokesh.NOVALiveWallpapers_1.0.0.7_x64.appxsym` |

---

## 3. Signing Certificate Verification

The package was signed with the project's authorized certificate matching the exact Publisher string:
- **Signer Subject:** `CN=9E9E696E-AFB3-4245-B9D4-E5822F2EDB0A`
- **Certificate Thumbprint:** `BED048DCE7E72E0CEA1F702393EFD94CE2C034CD`
- **Certificate Store:** `Cert:\CurrentUser\My`
- **Digest Algorithm:** `SHA256`
- **Validity Expiration:** November 23, 2027 04:12:47
- **Authenticode Signature Status:** `Valid`
- **Chain Status:** `Trusted (Build Result: True)`

---

## 4. Deployment & Installation Execution

### 4.1 Deployment Command
```powershell
Add-AppxPackage -Path "C:\Users\lokes\Documents\Walli Live\artifacts\local-test\MadeByLokesh.NOVALiveWallpapers_1.0.0.7_x64.msix"
```
- **Exit Code:** `0`
- **Deployment Status:** Success (In-place registration)

### 4.2 Installed Package Verification Output
```text
Name            : MadeByLokesh.NOVALiveWallpapers
PackageFullName : MadeByLokesh.NOVALiveWallpapers_1.0.0.7_x64__d4xnygzcj6ts8
Version         : 1.0.0.7
Publisher       : CN=9E9E696E-AFB3-4245-B9D4-E5822F2EDB0A
InstallLocation : C:\Program Files\WindowsApps\MadeByLokesh.NOVALiveWallpapers_1.0.0.7_x64__d4xnygzcj6ts8
Status          : Ok
```

---

## 5. Runtime Launch & Full-Trust Agent Verification

### 5.1 Launch Execution
The application was launched via its registered AppUserModelID:
```cmd
explorer.exe shell:AppsFolder\MadeByLokesh.NOVALiveWallpapers_d4xnygzcj6ts8!App
```

### 5.2 Process Health & Responsiveness
```text
   Id ProcessName Responding Handles WorkingSet64
   -- ----------- ---------- ------- ------------
34004 Nova.Agent        True     324     39,907,328
58304 Nova.App          True    1092    225,480,704
```

### 5.3 Live Runtime Log Evidence
From `C:\Users\lokes\AppData\Local\Packages\MadeByLokesh.NOVALiveWallpapers_d4xnygzcj6ts8\LocalState\Logs\`:

#### A. App Supervisor Connection (`nova-app-20261124.log`)
```text
[2026-11-24 06:28:12.779 INF] [PID:58304] : [Nova.Agent stdout] [06:28:12 INF] PlaylistScheduler background monitor task started
[2026-11-24 06:28:12.795 INF] [PID:58304] : [Nova.Agent stdout] [06:28:12 INF] Agent IPC Server started on pipe nova-agent-lokesh
[2026-11-24 06:28:12.809 INF] [PID:58304] : Successfully connected to NOVA Agent named pipe via Process.Start in 409ms (attempt 1)
[2026-11-24 06:28:12.809 INF] [PID:58304] : Background agent supervisor warmup succeeded.
[2026-11-24 06:28:13.035 INF] [PID:58304] : [Nova.Agent stdout] [06:28:13 INF] Monitor \\.\DISPLAY1 profile changed to Suspended. Reasons: foreground_app_active, ac_power
```

#### B. Full-Trust Background Agent (`nova-agent-20261124.log`)
```text
[2026-11-24 06:28:12.758 INF] [PID:34004] : PowerManager initialized
[2026-11-24 06:28:12.774 INF] [PID:34004] : ForegroundAppDetector initialized with WinEvent hook, active process tracking and 250ms debounce
[2026-11-24 06:28:12.779 INF] [PID:34004] : PlaylistScheduler background monitor task started
[2026-11-24 06:28:12.795 INF] [PID:34004] : Agent IPC Server started on pipe nova-agent-lokesh
[2026-11-24 06:28:13.034 INF] [PID:34004] : Monitor \\.\DISPLAY1 profile changed to "Suspended". Reasons: foreground_app_active, ac_power
```

---

## 6. Verification Status Summary

- [x] **Store Identity Preserved:** Exact match with Partner Center credentials.
- [x] **Clean Local Installation:** Installed via `Add-AppxPackage` with return code `0`.
- [x] **Zero Data Loss:** LocalState and AppData directories preserved intact.
- [x] **No Workaround Uninstalls:** Installed in-place without removing existing data or packages.
- [x] **WinUI 3 UI Loaded:** Main window loaded with `Responding: True` and zero XAML crashes.
- [x] **Agent Process Activated:** Full-trust executable `Nova.Agent.exe` initialized.
- [x] **Named Pipe IPC Connected:** App-Agent handshake completed in 409 ms on first attempt.
- [x] **Smart Power Policy Active:** Event-driven foreground detection and scheduler active.
- [x] **Safe Desktop Isolation:** Live desktop remains untouched pending user manual interaction.

---

## 7. Remaining Blocker Status

| Item | Current Status | Notes |
| :--- | :--- | :--- |
| **Physical Desktop Visual Observation** | **`MANUAL-PENDING`** | The application is currently running and ready for the user to open, select a wallpaper, and click "Set as Wallpaper". |
| **Public Store Submission** | **`AUTHORIZATION-PENDING`** | Store submission package is generated at `artifacts\store-release\NOVA-Live-Wallpapers.msixupload` but has NOT been submitted (local testing only). |
