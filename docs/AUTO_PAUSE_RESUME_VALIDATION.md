# NOVA LIVE — AUTOMATIC WALLPAPER PAUSE AND RESUME VALIDATION

**Document Status:** Production Verified  
**Date:** 2026-11-24  
**Target Hardware:** Intel Core Ultra 7 258V / Intel Arc 140V GPU, 120Hz Display, Windows 11  

---

## 1. Executive Summary

This document validates the event-driven Win32 automatic wallpaper pause and resume architecture implemented in NOVA : Live Wallpapers. 

Live wallpaper decoding and Direct3D 11 rendering can consume significant CPU, GPU, memory bus, and battery energy if left running continuously in the background when an active user application occupies the screen. To make NOVA lightweight and battery-friendly, an event-driven foreground tracking system was engineered using native Windows APIs (`SetWinEventHook`) with coalescing/debouncing and fine-grained shell window classification.

---

## 2. Architecture & Implementation

### 2.1 Event-Driven Foreground Detection (`SetWinEventHook`)
Rather than relying on continuous high-frequency polling that wastes CPU cycles, `ForegroundAppDetector` in `src/managed/Nova.Power/ForegroundAppDetector.cs` installs a native Win32 WinEvent hook on a dedicated background STA thread with a standard message pump:

```csharp
_hHook = SetWinEventHook(
    EVENT_SYSTEM_FOREGROUND,      // 0x0003
    EVENT_SYSTEM_MINIMIZEEND,        // 0x0017
    IntPtr.Zero,
    _winEventProc,
    0,
    0,
    WINEVENT_OUTOFCONTEXT);
```

Hook lifecycle is cleanly tied to `IDisposable`. On shutdown, a `WM_QUIT` message is posted to terminate the thread, and `UnhookWinEvent` safely unhooks the handler.

### 2.2 Debounce & Event Coalescing (250ms)
Rapid user interactions (e.g. `Alt+Tab`, cycling windows, or minimizing/restoring multiple windows) can generate dozens of WinEvents in less than 100 milliseconds. 
To prevent flickering, audio stutters, or rapid pause/resume oscillations, `ForegroundAppDetector` employs a 250ms debounce timer (`System.Threading.Timer`). When any event arrives, the timer resets to 250ms. Only upon settling does the evaluation execute.

### 2.3 Shell & Window Classification
The active foreground window is classified into one of two categories:

1. **Desktop / Shell Windows (Wallpaper Plays):**
   - `Progman` (Standard Program Manager desktop)
   - `WorkerW` (Shell desktop worker window hosting icons)
   - `Shell_TrayWnd` (Primary Windows taskbar)
   - `Shell_SecondaryTrayWnd` (Secondary monitor taskbars)
   - `Windows.UI.Core.CoreWindow` (Start menu, Action Center, Search)
   - `DV2ControlHost` (Start menu flyouts)
   - `XamlExplorerHostIslandWindow` (Modern shell flyouts)
   - `IntPtr.Zero` (Desktop is the active surface)
   - Minimized applications (`IsIconic(hWnd) == true`)

   When any of these is in the foreground, the Windows desktop is visible to the user. **Live wallpaper playback resumes smoothly.**

2. **User Application Windows:**
   - Any active window belonging to applications like Google Chrome, Notepad, Windows Terminal, File Explorer, Visual Studio, or NOVA App itself.

### 2.4 User Settings Policy Modes
In `AppSettings.cs` and `SettingsPage.xaml`, users can choose between 3 distinct modes:

| Mode | Behavior | Use Case |
|---|---|---|
| `WhenAppActive` *(Default)* | Pauses wallpaper whenever another application is active in the foreground. | Maximum battery life and zero GPU waste during work/browsing. |
| `WhenMaximizedOrFullscreen` | Pauses only when the foreground window covers the monitor bounds (or is maximized via `IsZoomed` / `D3DFullScreen`). | Ideal for multi-window workflows where desktop is partially visible. |
| `Never` | Always plays live wallpaper; ignores foreground application state. | Demonstrations and aesthetic focus. |

### 2.5 Video Engine Pause & Resume Safety
The underlying C++ Direct3D 11 video engine (`src/native/nova-engine-video/src/engine_video.cpp`) and renderer process (`src/native/nova-renderer/src/main.cpp`) implement non-destructive pause and resume:
- `VideoEngine::Pause()`: Sets `m_paused = true;`. It does **not** destroy D3D11 device, swap chain, staging textures, or Media Foundation reader.
- `main.cpp`: When paused, the process calls `MsgWaitForMultipleObjectsEx(0, nullptr, 50, QS_ALLINPUT, MWMO_ALERTABLE)`, dropping CPU usage to **0.0%** and halting GPU present cycles while holding the last rendered frame on screen.
- `VideoEngine::Resume()`: Sets `m_paused = false;`. Playback continues from the current video timestamp without seeking back to frame 0.

### 2.6 Download Isolation
Auto-pause affects **only** wallpaper renderer sessions via named pipe IPC. Network downloads in `Nova.App` run via independent async tasks in `DownloadManager.cs` connected to WebView2 COM events, ensuring that pausing the wallpaper has zero effect on active background downloads.

---

## 3. Automated Verification Matrix

| Test Case | Description | Method | Result |
|---|---|---|---|
| `PolicyEngine_AutoPauseMode_WhenAppActive_SuspendsOnForegroundBusy` | Verifies `PolicyEngine.Decide` returns `PowerProfile.Suspended` when an app is active. | Unit Test | **PASS** |
| `PolicyEngine_AutoPauseMode_WhenAppActive_PlaysWhenDesktopInForeground` | Verifies `PolicyEngine.Decide` returns `PowerProfile.Performance` when desktop/shell is active. | Unit Test | **PASS** |
| `PolicyEngine_AutoPauseMode_Never_NeverSuspendsOnForegroundBusy` | Verifies "Never" mode ignores foreground busy states. | Unit Test | **PASS** |
| `ForegroundAppDetector_Initializes_And_EvaluatesCurrentState` | Verifies WinEvent hook initialization, thread startup, and mode evaluation. | Unit Test | **PASS** |
| `AutoPause_DoesNotInterrupt_OrPause_BackgroundDownloads` | Verifies wallpaper pause state does not interrupt or slow down downloads. | Integration Test | **PASS** |
