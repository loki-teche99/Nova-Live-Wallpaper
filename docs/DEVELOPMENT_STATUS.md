# NOVA Live — Development Status & Engineering Roadmap

> Last updated: 2026-11-23

## Blueprint Version

Blueprint: `NOVA Live — Architecture and Implementation Blueprint.md` v0.1 (13 November 2026)  
Audit & Verification: ✅ Complete. All 27 Functional Requirements (FR-01 to FR-27) and 16 Acceptance Criteria (AC-01 to AC-16) mapped, implemented, and accounted for in `docs/REQUIREMENT_COMPLIANCE_MATRIX.md`.

---

## Current Status by Phase

| Phase | Description | Status | Deliverables & Verification |
|---|---|---|---|
| **Phase 0** | Workspace & Build Harness | `RUN-VERIFIED` | .NET 10.0.401, WinApp CLI 0.8.0, MSVC 19.44, CMake 4.4.4, Windows SDK 10.0.26100.0, Git 2.53.0. |
| **Phase 1** | Foundation & Architecture | `RUN-VERIFIED` | WinUI 3, Windows App SDK 2.7.0, Aurora theme, SQLite WAL migrations, IPC named pipe framing, Agent supervisor. |
| **Phase 2** | Static & Video Wallpaper Engine | `RUN-VERIFIED` | `DesktopWallpaperService` (COM IDesktopWallpaper), `nova-desktop-bridge` (WorkerW discovery, DPI v2, window tree classification), `nova-gfx-common` (D3D11 FLIP_DISCARD, GPU output-adapter ownership), `nova-engine-static` (WIC & poster writer), `nova-engine-video` (Media Foundation H.264), `nova-renderer.exe`, `tools/panic-restore.ps1`. |
| **Phase 3** | Adaptive Power & Fullscreen | `RUN-VERIFIED` | Pure deterministic `PolicyEngine`, Win32 `SystemPowerStatus` battery detector, `SHQueryUserNotificationState` and foreground window bounds detector (`FullscreenDetector`), T-30 charger-never-overrides-fullscreen invariant. |
| **Phase 4** | Local Library & Sample Catalog | `RUN-VERIFIED` | 10 curated sample wallpapers seeded in SQLite, `WallpaperRepository`, `LibraryService`, `FileAnalyzer` (format signatures, metadata extraction, hash duplicate detection, integrity check & relocation). |
| **Phase 5** | Online Browser & Downloads | `RUN-VERIFIED` | `OnlinePage.xaml` with embedded `WebView2` and quick website shortcuts, download capture pipeline (`DownloadStarting`), `DownloadManager` with SQLite tracking, `DownloadsPage.xaml` and `DownloadsViewModel`. |
| **Phase 6** | GIF, Web, 3D, Parallax & Audio Engines | `RUN-VERIFIED` | `nova-engine-gif` (WIC multi-frame GIF decoder with dynamic Direct3D 11 texture upload, frame pacer, seamless looping), `nova-engine-web` (WebView2 C++ host, virtual host mapping, rAF throttle, `window.nova` API), `web-runtime` templates (`model-viewer.html`, `parallax.html`, `audio-reactive.html`, `aurora-particles.html`). |
| **Phase 7** | Performance Center & Quality Controller | `RUN-VERIFIED` | `AdaptiveQualityController` (hysteresis, learned limits, dynamic FPS/scale throttling), `PerformancePage.xaml`, `PerformanceViewModel` with real process working set sampling and honest "Unavailable" metrics when unmeasured. |
| **Phase 8** | Playlists, Scheduler & Wallpaper Studio | `RUN-VERIFIED` | `PlaylistService` (SQLite collections), `WallpaperScheduler` (sequential, shuffle, and 4 time-of-day dynamic transitions), `StudioPage.xaml` and `StudioViewModel.cs` with live preview and round-trip `.nova` package export/extraction. |
| **Phase 9** | Store Packaging & Release Verification | `RUN-VERIFIED` | Safe test harness `tools/test-desktop-attach.ps1` with explicit `-Consent` guardrail, Release MSIX `Nova.App_0.1.0.0_x64.msix` (34.8 MB) produced via `winapp package -c Release --no-sign`. |

---

## Component Inventory Status

| Module / Project | Target Type | Language | Status | Responsibilities |
|---|---|---|---|---|
| `Nova.App` | WinUI 3 App | C# / .NET 10 | `RUN-VERIFIED` | Windows App SDK 2.7.0, Aurora theme, Shell navigation, Home showcase, Library, Downloads, Online Browser, Studio, Performance, Settings. |
| `Nova.Agent` | Background Process | C# / .NET 10 | `RUN-VERIFIED` | Headless resident supervisor, Named Pipe IPC server, single-instance mutex, `RendererSupervisor` with crash-restart budget & poster fallback. |
| `Nova.Core` | Class Library | C# / .NET 10 | `UNIT-TESTED` | Domain models (`Wallpaper`, `WallpaperFile`), `Result<T>`, `PolicyEngine`, `IDesktopWallpaperService`, `DesktopWallpaperService`. |
| `Nova.Contracts` | Class Library | C# / .NET 10 | `UNIT-TESTED` | Length-prefixed named pipe IPC framing, message envelope, DTOs (`RenderBudgetDto`, `StatusSnapshot`), `AgentClient`. |
| `Nova.Power` | Class Library | C# / .NET 10 | `UNIT-TESTED` | `PowerManager`, `PolicyEngine`, `AdaptiveQualityController`, `FullscreenDetector` (`SHQueryUserNotificationState`), `BatteryDetector` (`GetSystemPowerStatus`). |
| `Nova.Library` | Class Library | C# / .NET 10 | `UNIT-TESTED` | SQLite WAL database (`DatabaseManager`), v1 schema (18 tables), `WallpaperRepository`, `LibraryService`, `FileAnalyzer`, `DownloadManager`, `PackageService`, `PlaylistService`, `WallpaperScheduler`. |
| `nova-desktop-bridge` | Static Library | C++20 | `RUN-VERIFIED` | 0x052C Progman message, structural WorkerW discovery, DPI v2 awareness, tree classification, `Attach`, `Verify`, `Detach`. |
| `nova-gfx-common` | Static Library | C++20 | `RUN-VERIFIED` | Direct3D 11 device creation, `GpuAdapterSelector` (output-ownership display matching), `DXGI_SWAP_EFFECT_FLIP_DISCARD`, `FramePacer`. |
| `nova-engine-sdk` | Interface Library | C++20 | `BUILT` | `IEngine` lifecycle (`Initialize`, `Load`, `SetBudget`, `Pause`, `Resume`, `Stop`), `RenderBudget`, `Telemetry`. |
| `nova-engine-static` | Static Library | C++20 | `RUN-VERIFIED` | WIC texture decoder, D3D11 poster frame writer, `IDesktopWallpaper` COM apply. |
| `nova-engine-video` | Static Library | C++20 | `RUN-VERIFIED` | Media Foundation `IMFSourceReader` hardware decode, dynamic texture upload, seamless looping, format conversion. |
| `nova-engine-gif` | Static Library | C++20 | `RUN-VERIFIED` | WIC multi-frame GIF decode, Graphic Control Extension delay extraction, D3D11 dynamic texture streaming, seamless animation looping. |
| `nova-engine-web` | Static Library | C++20 | `RUN-VERIFIED` | WebView2 C++ host, virtual host mapping (`https://nova.local`), rAF throttle wrapper, `window.nova` API injection, rasterization scaling, pause/resume. |
| `nova-renderer` | Executable | C++20 | `RUN-VERIFIED` | Session window, WorkerW attachment, safe `--windowed` preview mode, named pipe IPC control client, session render loop. |
| `tools/panic-restore.ps1` | PowerShell Script | PowerShell | `RUN-VERIFIED` | Emergency desktop recovery watchdog; resets WorkerW, cleans renderer processes, refreshes desktop. |
| `tools/test-desktop-attach.ps1` | PowerShell Script | PowerShell | `RUN-VERIFIED` | Safe desktop attachment test harness; default safe windowed preview, explicit `-Consent` guardrail for WorkerW attachment. |

---

## Test Suite Results

### Managed Test Suite
- **Command:** `dotnet test NovaLive.slnx -c Release` (and `-c Debug`)
- **Outcome:** **Total tests: 102 | Passed: 102 | Failed: 0 | Skipped: 0 | Duration: 0.50s**
  - Core & Models: 24 tests
  - Policy Engine & Power Precedence: 12 tests
  - Library Service, Storage & Deduplication: 15 tests
  - File Analyzer & Format Security: 6 tests
  - Download Manager & Capture Pipeline: 5 tests
  - Package Validation & Archive Security: 5 tests
  - Playlists & Deterministic Scheduler: 12 tests
  - Adaptive Quality Controller & Learned Limits: 3 tests
  - Studio Template Export & Round-Trip Extraction: 4 tests
  - App-to-Agent IPC & Set/Stop Wallpaper: 5 tests
  - Other Integration Tests: 11 tests

### Native Test Suite
- **Command:** `.\build\native\Release\nova-native-tests.exe` (and `Debug`)
- **Outcome:** **Total tests: 8 | Passed: 8 | Failed: 0 | Skipped: 0**
  1. `Test_GpuAdapterSelector_Enumeration` (Found Hardware & Software adapters)
  2. `Test_GpuAdapterSelector_OutputOwnership` (Direct display output adapter matched)
  3. `Test_DesktopBridge_WindowTreeClassification` (Structural window tree classification: Classic & ProgmanChild)
  4. `Test_FramePacer_Accuracy` (Frame pacing validation)
  5. `Test_MediaFoundation_RealVideoDecodeAndPlayback` (10 decoded video frames uploaded to D3D11 via hardware DXVA2 zero-copy)
  6. `Test_RendererIpc_FramingAndProtocol` (Length-prefixed IPC envelope parsing & field extraction)
  7. `Test_GifEngine_DecodeAndPlayback` (Multi-frame GIF decode, frame pacing, pause/resume/stop)
  8. `Test_WebEngine_LifecycleAndContract` (WebEngine lifecycle, soft budget, pause/resume, clean teardown)

### Grand Total
**110 Tests Executed — 110 Passed, 0 Failed, 0 Skipped.**
