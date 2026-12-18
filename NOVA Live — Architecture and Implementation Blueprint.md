# NOVA Live — Architecture and Implementation Blueprint

Version 0.1 for approval. Prepared 13 November 2026. Planning only: no application code is included or implied until you approve this blueprint.

## 0. How to read this document

Evidence labels are used on technical claims so you can see what is confirmed and what is not.

- **\[V\]** Verified against official or primary sources during this session (links in section 2).
- **\[D\]** A documented Windows or WebView2 API that I am confident exists, but did not re-fetch this session. Confirm in Phase 0.
- **\[A\]** An assumption. Each one has a validating spike (S-xx) or test (T-xx) in the roadmap.
- **\[U\]** Depends on undocumented or unsupported shell behaviour. Isolated behind one module and covered by a fallback.

ID prefixes: ADR = architecture decision, FR = functional requirement, NFR = non-functional requirement, S = Phase 0 spike, T = test, R = risk.

Mermaid diagrams are written as fenced code blocks. If your viewer does not render them, paste them into any Mermaid live editor.

## 1. Executive specification

NOVA Live is a Windows 11 x64 desktop application that combines five things: a native-feeling WinUI 3 shell, a built-in WebView2 website browser, a first-class download manager, an independent local wallpaper library, and a one-action Set as Wallpaper engine that picks the right renderer automatically. Its differentiator is measurable efficiency: a deterministic power policy plus a per-wallpaper quality controller, so each wallpaper runs at the lowest cost that still looks right for the current power, visibility and load conditions.

What NOVA Live is not: it has no cloud backend, no in-app AI generation, no mandatory API key, no Electron, no Windows service, and no administrator requirement. AI-made assets are generated elsewhere and imported.

### 1.1 Twelve decisions that shape everything

| ADR | Decision | Why it matters |
| --- | --- | --- |
| ADR-1 | At most two kinds of resident process: **NOVA.Agent** (headless, owns tray, power policy, supervision) and one **nova-renderer.exe** per active animated wallpaper session. **NOVA.App** (WinUI 3) starts on demand and can be closed while wallpapers keep playing. | You do not pay UI memory while a wallpaper plays. It also answers your question on whether the tray needs its own process: yes, and the Agent is that process. |
| ADR-2 | One native renderer executable hosts the Video, GIF, Native 3D and Web engines as in-process modules, selected per session. Isolation boundary is the session, not the engine class. | One native codebase and one DesktopBridge client. A crash takes down one monitor's wallpaper, never the UI. |
| ADR-3 | Desktop embedding uses a version-aware DesktopBridge with structural window discovery and self-verification. Fallback is a poster frame applied as a static wallpaper through IDesktopWallpaper. | Animated embedding is the only part of the product that relies on undocumented shell behaviour \[U\]. It must be contained. |
| ADR-4 | Video backend is Media Foundation plus Direct3D 11 behind an IVideoBackend interface. FPS reduction is delivered mainly through pause, present-skipping and pre-transcoded Optimize variants, not by pretending frame-dropping saves decode work. | Honest efficiency model, see section 7. |
| ADR-5 | Power policy is a pure deterministic function inside the Agent. Renderers are executors of a RenderBudget message. | Testable without hardware: feed a table of inputs, assert outputs. |
| ADR-6 | IPC is Windows named pipes with length-prefixed JSON messages, a versioned envelope, per-user ACL and client-PID verification. | Low-rate control traffic does not justify protobuf or gRPC. |
| ADR-7 | SQLite in WAL mode through Microsoft.Data.Sqlite, hand-written SQL, forward-only migrations. Library files live outside the app data folder. | Zero cost, zero service, safe to share between App and Agent. |
| ADR-8 | Primary distribution is MSIX through the Microsoft Store (individual registration is free \[V\]). Secondary is a portable ZIP. | Free signing and hosting path; see section 18. |
| ADR-9 | Lively Wallpaper is GPL-3 licensed \[V\]. We study its behaviour and public documentation but do not copy code. Decide NOVA's own licence in Phase 0. | Copying GPL code would force NOVA to be GPL. |
| ADR-10 | Windows App SDK 2.x stable and .NET 10 LTS. Pin exact versions in Phase 0. | See section 2 for what changed since your brief was written. |
| ADR-11 | Windows 11 x64 only for v1. ARM64 and Windows 10 are not targets. | Smaller test matrix. |
| ADR-12 | No backend. An optional remote catalogue is a static JSON file on a free static host. | Zero cost, nothing to operate. |

## 2. Verified technology baseline

| Component | Choice | Evidence | Notes |
| --- | --- | --- | --- |
| Windows App SDK | 2.x stable line. Release channels page lists 2.4.0 released 08/13/2026 as stable; a 2.4 experimental build dated 08/25/2026 also exists \[V\] | https://learn.microsoft.com/windows/apps/windows-app-sdk/release-channels | Your brief said latest stable without a number. Version 1.8 was in Maintenance with end of servicing 09/09/2026, which has already passed, so do not start on 1.8 \[V\]. The lifecycle table shows the 2.x line with end of servicing 04/29/2027 \[V\], so budget a yearly SDK upgrade. Re-check the latest patch on the day Phase 1 starts. |
| .NET | .NET 10 LTS. Release 11 Nov 2025, end of support 14 Nov 2028; latest patch seen 10.0.14 on 25 Oct 2026 \[V\] | https://dotnet.microsoft.com/platform/support/policy/dotnet-core | .NET 8 and 9 reach end of support on 10 Nov 2026 \[V\], so 10 is the only sensible LTS choice. |
| UI | WinUI 3 via Windows App SDK | Lively itself ships a WinUI 3 plus Windows App SDK UI \[V\], proving the stack works for this product class | https://github.com/rocksdanister/lively |
| Browser | WebView2 Evergreen runtime | Download events and operations: DownloadStarting, BytesReceivedChanged, StateChanged, Pause, Resume, Cancel, CanResume, ResultFilePath, MimeType, ContentDisposition \[V\] | https://learn.microsoft.com/microsoft-edge/webview2/reference/winrt/microsoft\_web\_webview2\_core/corewebview2downloadoperation |
| Native renderer | C++20, MSVC, CMake, Direct3D 11, DXGI, Media Foundation, HLSL | Standard Windows SDK components \[D\] | D3D12 is not justified for a video or light 3D wallpaper. |
| Database | SQLite via Microsoft.Data.Sqlite | Public-domain engine, MIT wrapper \[D\] |  |
| Static wallpaper | IDesktopWallpaper COM interface | https://learn.microsoft.com/windows/win32/api/shobjidl\_core/nn-shobjidl\_core-idesktopwallpaper \[D\] | Per-monitor set, position, enumerate monitors. |
| Remote catalogue host | GitHub Pages: published site 1 GB, soft bandwidth 100 GB per month, 10 builds per hour soft limit, and the terms disallow using it to run a commercial business or SaaS \[V\] | https://docs.github.com/en/pages/getting-started-with-github-pages/github-pages-limits | A small JSON directory is fine; hosting wallpapers is not. |
| Store signing | Individual Microsoft Store registration is free and needs no credit card; ID plus selfie verification \[V\]. Company accounts also became free in May 2026 \[V\]. Microsoft also states free signing and hosting for MSIX \[V\] | https://blogs.windows.com/windowsdeveloper/2025/09/10/free-developer-registration-for-individual-developers-on-microsoft-store/ | Confirm that India is in the supported markets before relying on it (S-12). |

## 3. Functional requirements

| ID | Requirement | Phase |
| --- | --- | --- |
| FR-01 | Static wallpapers (JPG, PNG, BMP, WebP) per monitor through IDesktopWallpaper, no resident process | 2 |
| FR-02 | Video wallpapers: MP4 with H.264 first; HEVC, VP9, AV1 and WebM according to spike S-03 results | 2 |
| FR-03 | Animated wallpaper behind desktop icons, taskbar and apps unaffected, multi-monitor | 2 |
| FR-04 | Handle Explorer restart, lock and unlock, display sleep and wake, system suspend and resume, resolution and DPI change, safe shutdown | 2 and 3 |
| FR-05 | Five power profiles (Performance, Balanced, Eco, Ultra Eco, Suspended) with configurable thresholds, hysteresis and defined precedence | 3 |
| FR-06 | Pause when a fullscreen game or application is foreground; resume on exit | 3 |
| FR-07 | Local library: import, SHA-256 duplicate detection, thumbnails, missing-file repair, library relocation | 4 |
| FR-08 | Wallpaper analyzer: real signature, MIME, resolution, FPS, codec, audio presence, resource class | 4 |
| FR-09 | Single Set as Wallpaper action: verify, identify, choose engine, apply to selected monitors, persist state | 4 |
| FR-10 | Built-in browser: tabs, address bar, back, forward, reload, stop, progress, favicon, history, persistent profile, external-browser fallback | 5 |
| FR-11 | Website directory tiles: add, edit, remove, favicon | 5 |
| FR-12 | Download manager: capture, progress, speed, pause, resume, cancel, retry, verify, quarantine, atomic finalize, unread badge, toast | 5 |
| FR-13 | Fallbacks for uncapturable downloads: manual import and optional watched-folder import | 5 |
| FR-14 | Animated GIF wallpapers | 6 |
| FR-15 | Interactive web wallpapers from validated packages, with a NOVA runtime API for power-state hints | 6 |
| FR-16 | GLB and glTF native 3D wallpapers | 6 |
| FR-17 | Parallax and depth-map wallpapers (image plus depth map) | 6 |
| FR-18 | Audio-reactive wallpapers | 6 and 7 |
| FR-19 | Adaptive quality controller with per-wallpaper learned limits | 7 |
| FR-20 | Soft resource budgets | 7 |
| FR-21 | Performance Center showing only measured values; unavailable metrics shown as unavailable | 3 basic, 7 full |
| FR-22 | Playlists, scheduler, time-of-day dynamic wallpapers | 8 |
| FR-23 | Wallpaper Studio and .nova export and import | 8 |
| FR-24 | Automatic renderer crash recovery | 2 |
| FR-25 | Onboarding, settings, tray, themes, high-DPI | 1 |
| FR-26 | Library move, rebuild index, metadata backup and export | 4 and 9 |
| FR-27 | Installer, startup task, update path, uninstall preserves user files | 9 |

## 4. Non-functional requirements

These are design targets, not measurements. Every numeric target is validated on the ThinkPad X1 Carbon Gen 13 in the benchmark plan (section 20) and then adjusted.

| ID | Requirement |
| --- | --- |
| NFR-01 | Static wallpaper applied: zero renderer processes. Suspended state: no rendering and no frame callbacks; measured CPU indistinguishable from idle. |
| NFR-02 | With the UI closed, only the Agent and renderer sessions are resident. |
| NFR-03 | Apply latency targets: static under 1 s, first video frame under 1.5 s on the dev machine \[A, S-04\]. |
| NFR-04 | Resume from pause, unlock or fullscreen exit under 300 ms to first presented frame \[A, T-31\]. |
| NFR-05 | A renderer crash never affects the App or Agent. Auto-restart up to 3 times in 60 seconds, then fall back to the poster frame and report Failed. |
| NFR-06 | No administrator rights, no Windows service, no kernel components, no code injection. |
| NFR-07 | No fabricated metrics. Unavailable data is displayed as unavailable. |
| NFR-08 | Privacy: telemetry is local only; browsing history and downloads metadata never leave the device; user imports are never uploaded. |
| NFR-09 | Accessibility: full keyboard navigation, Narrator labels, contrast in both themes, usable at 200 percent scaling. |
| NFR-10 | Data safety: user files are never deleted without explicit confirmation; finalization is atomic; library survives uninstall. |
| NFR-11 | Compatibility: currently serviced Windows 11 releases, tested through a VM matrix because the dev laptop covers only one build. |
| NFR-12 | Observability: structured local logs with levels, rotation and a one-click diagnostic bundle that excludes browsing data by default. |
| NFR-13 | Maintainability: IPC contracts are versioned and contract-tested; engines depend only on the renderer SDK interfaces. |

## 5. System architecture

### 5.1 C4 level 1: context

```mermaid
flowchart LR
  U[User] --> APP[NOVA Live]
  APP --> SITES[Wallpaper websites shown in WebView2]
  APP --> WIN[Windows shell: desktop, power, display, session]
  APP -.optional.-> CAT[Static catalogue JSON on free host]
  U -.manual import.-> AI[External AI and 3D tools]
  AI -.files.-> APP
```

### 5.2 C4 level 2: containers

```mermaid
flowchart TB
  subgraph S[User session on Windows 11]
    APP[NOVA.App WinUI 3 on demand]
    AGENT[NOVA.Agent headless tray and supervisor]
    R1[nova-renderer.exe session A]
    R2[nova-renderer.exe session B]
    WV[WebView2 runtime processes]
  end
  DB[(nova.db SQLite WAL)]
  LIB[(Library folder chosen by user)]
  APP <-->|named pipe| AGENT
  AGENT -->|spawn and control pipe| R1
  AGENT -->|spawn and control pipe| R2
  R1 --> WV
  APP --> WV
  APP --> DB
  AGENT --> DB
  APP --> LIB
  R1 --> LIB
```

### 5.3 Process architecture

The brief proposed twelve components. Most are libraries, not processes. Creating a process costs memory, startup time and an IPC surface, so a process must earn its place by providing isolation or lifetime independence.

| Process | Language | Lifetime | Hosts these modules | Notes |
| --- | --- | --- | --- | --- |
| NOVA.App | C#, WinUI 3 | Only while the window is open | UI, LibraryManager (write side), DownloadManager, Browser, Analyzer UI | Owns the WebView2 browser, so downloads are managed here. Closing the window releases its memory. |
| NOVA.Agent | C#, unpackaged-style headless, evaluate NativeAOT in Phase 1 \[A, S-01\] | Starts at login if enabled, otherwise on first apply | Tray icon (Win32 Shell\_NotifyIcon through CsWin32, not WinForms), PowerManager, SystemMonitor, PolicyEngine, DesktopBridge shell watcher, renderer supervisor, IPC server | The only always-resident managed process. Its idle footprint is a tracked metric. |
| nova-renderer.exe | C++20 | One per active animated wallpaper session | DesktopBridge attach, VideoEngine, GifEngine, GraphicsEngine, WebEngine, frame pacer, telemetry emitter | Same-wallpaper-on-all-monitors uses one process with several windows and swap chains, sharing the decoder. Different wallpapers use separate processes. |
| WebView2 browser processes | Microsoft | Managed by runtime | Browser tab content and web wallpapers | The Web engine runs in the renderer process through WebView2 hosting; the runtime spawns its own child processes. |

Libraries, not processes: NOVA.Core (settings, lifecycle, result types), NOVA.PowerManager, NOVA.SystemMonitor, NOVA.LibraryManager, NOVA.DownloadManager, NOVA.Contracts (IPC DTOs, shared by C# and a generated C++ header).

### 5.4 Renderer session lifecycle

```mermaid
stateDiagram-v2
  [*] --> Starting
  Starting --> Attaching: Hello accepted
  Attaching --> Running: shell attach verified
  Attaching --> Failed: attach failed after retries
  Running --> Throttled: budget reduced
  Throttled --> Running: budget restored
  Running --> Paused: policy Suspended or fullscreen
  Throttled --> Paused
  Paused --> Running: policy lifted
  Running --> Recovering: renderer exit or heartbeat lost
  Recovering --> Starting: attempts remaining
  Recovering --> Failed: 3 attempts in 60 s
  Failed --> [*]: poster frame applied
```

### 5.5 Sequence: Set as Wallpaper

```mermaid
sequenceDiagram
  participant UI as NOVA.App
  participant AG as NOVA.Agent
  participant DB as SQLite
  participant R as nova-renderer
  UI->>AG: SetWallpaper(wallpaperId, monitorIds)
  AG->>DB: load file record and settings
  alt file missing or hash mismatch
    AG-->>UI: Error(NeedsRelocateOrRedownload)
  else ok
    AG->>AG: engine selection from cached analysis
    AG->>R: spawn with session id and pipe name
    R-->>AG: Hello(contractVersion, capabilities)
    AG->>R: Load(path, engineParams, RenderBudget)
    R->>R: DesktopBridge.Attach(monitor)
    R-->>AG: Attached and first frame presented
    AG->>DB: save applied state
    AG-->>UI: Applied
  end
```

**Where the universal download fits.** Set as Wallpaper on an item that is not yet local only works when NOVA holds a legitimate direct download source: our own sample catalogue, or a URL the user pasted. For arbitrary third-party websites, NOVA cannot know a file's URL before the user clicks the site's own download button. So the flow for browsed content is: user clicks the site's download, NOVA captures it, and the completion toast and Downloads page offer Set as Wallpaper immediately. This is the honest meaning of universal in a no-scraping design.

## 6. Windows desktop integration (DesktopBridge)

This is priority 1 and also the riskiest module. Windows has no public API for embedding an arbitrary animated window behind the desktop icons. Everything animated therefore rests on shell behaviour that is observed, not promised \[U\].

### 6.1 Static wallpapers (documented path)

Use IDesktopWallpaper \[D\]: SetWallpaper(monitorId, path), SetPosition for fit modes, GetMonitorDevicePathAt and GetMonitorRECT for enumeration. No NOVA process needs to stay alive for a static wallpaper (NFR-01). The monitor device path string is the stable monitor key stored in the database, not a monitor index.

### 6.2 Animated embedding: options compared

| Option | How | Verdict |
| --- | --- | --- |
| A. Progman message plus WorkerW reparenting | Send the undocumented 0x052C message to Progman so the shell creates a WorkerW behind the icons, then SetParent the renderer window into it. This is the long-standing community technique \[U\]; Lively is a working open-source example of the product class \[V\] | **Chosen**, wrapped in structural discovery and verification. |
| B. Child of Progman directly | Observed layout on some newer Windows 11 builds, where the usable WorkerW sits under Progman rather than as a top-level sibling \[A, S-02\] | Implemented as a second strategy behind the same interface. |
| C. Bottom-most top-level window | HWND\_BOTTOM, no reparenting | Rejected as primary: it covers desktop icons, violating the requirement. |
| D. Push frames through IDesktopWallpaper | Render to bitmaps and set them repeatedly | Rejected for animation (disk and shell churn). Used only for the poster frame. |

### 6.3 Attach algorithm (no hardcoded handles)

1. Find Progman by window class. Send the 0x052C message with a short timeout. The exact wParam and lParam values that work vary across builds in community documentation, so S-02 tries the known combinations on each Windows build in the VM matrix.
2. Enumerate top-level windows and classify the layout by **structure**: locate the window tree that contains SHELLDLL\_DefView, then locate the WorkerW that is behind it (classic layout) or is a child of Progman (newer layout). Never key on a build number or a cached handle.
3. SetParent the renderer window to the chosen host, strip caption and border styles, set WS\_CHILD, and size it to the monitor rectangle converted into the host's client coordinates. Monitors left of or above the primary have negative virtual-screen coordinates, so conversion is mandatory.
4. Make the renderer per-monitor-v2 DPI aware and work in physical pixels.
5. Verify: parent chain correct, window visible, z-order below SHELLDLL\_DefView, first frame presented. Failure goes to the fallback ladder.

### 6.4 Shell, session and display events

| Event | Mechanism | Response |
| --- | --- | --- |
| Explorer restart | Registered message TaskbarCreated received by the Agent's message window \[D\] | The host WorkerW is destroyed and takes the child window with it. The renderer keeps its D3D device and decoder alive, recreates only the window and swap chain, and re-attaches. No full process restart. |
| Lock and unlock | WTSRegisterSessionNotification \[D\] | Suspend on lock, resume with zero debounce on unlock. |
| System sleep and resume | WM\_POWERBROADCAST suspend and resume events \[D\] | Suspend all; resume after the display is on. |
| Display change and DPI change | WM\_DISPLAYCHANGE, WM\_DPICHANGED, monitor device notifications \[D\] | Diff the monitor set; touch only affected sessions (section 11). |
| Remote Desktop session | SM\_REMOTESESSION and session notifications \[D\] | Suspend by default. |

### 6.5 Fallback ladder

- **L0** animated embed running.
- **L1** re-attach with backoff, 3 attempts.
- **L2** apply the wallpaper's poster frame through IDesktopWallpaper, tell the user plainly that animation could not be attached on this system, and disable animation for that session.
- **L3** restore the user's original wallpaper (recorded on first apply).

**Poster-frame invariant.** Whenever an animated wallpaper is applied, NOVA also sets its poster frame as the Windows static wallpaper. After a crash, an Explorer restart, a stop, or an uninstall, the desktop still looks right instead of showing a blank or a stale image. This costs one static apply.

### 6.6 Input to wallpapers

Windows delivers clicks to desktop icons, not to a window behind them. So interactivity is defined honestly: pointer-move reactive effects (parallax, particles following the cursor) are supported; clicks on the wallpaper are not promised. For pointer position use a Raw Input sink registered on the renderer window \[D\], with low-rate GetCursorPos as a fallback, active only while an interactive wallpaper is Running. Do not use global low-level hooks: they are intrusive and antivirus products flag such behaviour (Lively documents antivirus false positives \[V\]).

### 6.7 DesktopBridge risk analysis

| Risk | Likelihood | Mitigation |
| --- | --- | --- |
| A Windows update changes the shell hierarchy | Medium over a year | Strategy interface with two implementations, structural classification, VM test matrix on every new Windows build, kill switch that forces the L2 fallback, diagnostics report listing the detected layout. |
| Wallpaper hides desktop icons or blocks clicks | Low once verified | Attach verification plus T-05 and T-06 manual and automated checks. |
| Mixed DPI or negative coordinates mis-place the window | Medium | Dedicated multi-monitor test matrix (T-20 to T-24). |
| Virtual desktops, Win+D, Task View behaviour differs | Unknown | Spike S-02 includes these cases \[A\]. |
| User has a Windows wallpaper slideshow running | Low | Detect and warn, or disable it on first apply with consent. |
| Antivirus heuristics | Medium | No injection, no hooks, Store signing, honest installer metadata. |

## 7. Wallpaper engines

### 7.1 Format to engine routing

| Format | Engine | Extra dependency or caveat |
| --- | --- | --- |
| JPG, JPEG, PNG, BMP | Static | Windows Imaging Component, built in \[D\]. |
| WebP | Static | Decoder availability through WIC on a clean Windows 11 image \[A, S-09\]. Fallback: import-time conversion to PNG with libwebp (BSD-3, verify) . |
| GIF | GIF engine | WIC frame decode. Very large GIFs are transcoded to H.264 at import to avoid holding every frame in memory (see 7.3). |
| MP4 with H.264 | Video | Media Foundation, hardware decode where the driver exposes it. |
| WebM, VP9, AV1, HEVC | Video | Depends on installed Windows codec extensions and GPU decode support \[A, S-03\]. If absent, NOVA shows a precise unsupported-codec message naming the codec; it never claims support it cannot deliver. |
| GLB, glTF | Web engine first (three.js loader), native 3D later | See 7.4. |
| .nova or approved HTML package | Web | WebView2 plus the NOVA runtime API. |
| Depth-map parallax | Web engine first | Image plus depth map shader in WebGL. |

### 7.2 Video engine

Pipeline goal: compressed samples to GPU decode to GPU surface to swap chain, with no CPU readback.

Two Media Foundation designs are viable, and I do not know which is more power-efficient on the Arc 140V without measuring:

- **Design 1: IMFMediaEngine in DXGI frame-server mode.** Fewer lines of code, built-in audio, looping and A/V sync. Less control over pacing.
- **Design 2: IMFSourceReader with a DXGI device manager** feeding an ID3D11VideoProcessor for color conversion and scaling into the swap chain. More code, full pacing control.

Decision: start with Design 1; spike S-05 builds both for one H.264 file and compares GPU Video Decode, GPU 3D, CPU and package power. Switch only if Design 2 wins by a margin that matters. Both sit behind IVideoBackend so libmpv or an LGPL-licensed FFmpeg build could be added later if codec coverage proves insufficient. Do not add either now.

**What FPS reduction can and cannot do.** Your brief forbids decoding every frame and discarding to fake a lower rate. The honest position is that inter-coded video (H.264, HEVC, VP9, AV1) cannot be decoded at a lower rate without decoding its reference frames, so frame-dropping alone saves little decode work. The real levers are:

| Lever | Saves | Cost | Used for |
| --- | --- | --- | --- |
| Pause | Everything, no decode | Frozen image (poster frame) | Suspended profile |
| Present-skip | Color conversion, compositor, memory copies; not decode | Smoothness | Balanced, Eco as an interim step |
| Pre-transcoded variants (30, 15 fps, lower resolution) made by the Optimize action through the Media Foundation transcode API, using a hardware encoder MFT when present \[D\] | Decode and copy work in proportion to the variant | Disk space, one-time CPU or GPU encode | Balanced, Eco, Ultra Eco |
| Keyframe stepping | Possibly decode work for very low rates | Seek overhead may exceed savings | Ultra Eco candidate, validated by S-06 |

If no suitable variant exists, Ultra Eco degrades to Paused with the poster frame and the Performance Center states that explicitly. Variant switches happen at a loop boundary or while paused so the user never sees a hitch.

Other rules:

- Present through a flip-model swap chain with a frame-latency waitable object \[D\]. Target rate is the lesser of the video rate and the budget rate; on a 60 Hz display a 15 fps target is sync interval 4.
- Audio is muted by default. Audio is an explicit opt-in per wallpaper, ducked or muted whenever the wallpaper is not the foreground desktop.
- Memory: a ring of at most 3 to 4 surfaces, no system-memory frame copies. Verified with GPU process memory counters and PIX.
- If hardware decode is unavailable for the codec (checked through the D3D11 video decoder profile query \[D\]), fall back to software decode, cap at 1080p30, classify the wallpaper as High resource and say so.
- Playlists preload the next item only when a memory budget allows; otherwise accept a short gap.

### 7.3 GIF engine

Decode frames with WIC, store as a GPU texture strip, drive timing from per-frame delays with a sane minimum delay clamp. Estimate memory as frames x width x height x 4 bytes at import. Above a configurable threshold (initial proposal 128 MB, to be calibrated in Phase 6) transcode the GIF to H.264 and route it to the Video engine. This keeps GIF support without a memory blow-up.

### 7.4 Web engine

Use the WebView2 C++ controller hosted in the renderer window. Security and cost controls:

- Serve the package from a virtual host name mapped to its folder \[D\], never file URLs, so the page cannot read other disk locations.
- Default-deny networking by filtering web resource requests \[D\]; only hosts declared in the manifest and approved by the user are allowed.
- Disable dev tools, context menu, status bar, zoom, browser accelerator keys and script dialogs; cancel new-window requests; allow navigation only inside the package origin; deny all permission requests.
- **Audio-reactive without microphone permission:** the host captures system audio with WASAPI loopback \[D\], computes the spectrum natively, and posts it to the page through the web message channel \[D\]. Capture runs only when the wallpaper is Running and declared audio.

Runtime API exposed as window.nova (versioned): version, profile and onProfileChange, budget (fps cap, scale), visibility, pointer position, spectrum (when permitted), user properties JSON, and a ready signal.

**Throttling is cooperative plus enforced where possible.** WebView2 has no documented frame-rate cap, so:

1. Paused: hide the WebView and call its suspend method \[D\], which stops page work.
2. Reduced fps: inject a script at document start that wraps requestAnimationFrame and skips callbacks until the target interval elapses \[D\]. Because it runs before the package's own code, packages cannot cache the original function. The loop still wakes, but a skipped callback is nearly free and nothing new is composited \[A, S-08\].
3. Reduced resolution: lower the controller's rasterization scale \[D, S-08\].
4. Packages that implement window.nova.onProfileChange can additionally lower particle counts and effect quality themselves.

Web wallpapers are classified Medium or High until measured, because the WebView2 runtime spawns several processes of its own.

The product will not offer arbitrary website URLs as wallpapers. Only validated packages run in this engine.

### 7.5 Native 3D engine: recommendation to defer

Building a native Direct3D 11 glTF renderer (PBR, animation, skinning, lighting, LOD, culling) is a project the size of the rest of NOVA. My recommendation, which changes the order in your brief:

1. Ship GLB and parallax through the Web engine first, using three.js (MIT licence, verify) with a NOVA-authored viewer package.
2. Build the native engine only if spike S-10 shows the WebGL path costs materially more power than a native renderer for the same scene on the dev machine. Until then, the budget goes to reliability and the power engine, which are your priorities 1 and 2.

If built later: cgltf or tinygltf for parsing (both MIT, verify), forward renderer, render-scale target with an upscale pass, shadow-quality tiers, particle density tiers, LOD bias, frustum culling, and occlusion culling only if profiling shows a benefit for wallpaper-style scenes. Blender is not involved at any point.

### 7.6 Static engine

No process and no loop. Fit modes map to IDesktopWallpaper positions. Very large images are downscaled at import only if the user chooses Optimize, never silently.

## 8. Adaptive power engine

A standalone module (NOVA.PowerManager plus PolicyEngine) in the Agent. It has no dependency on rendering code.

### 8.1 Inputs

| Signal | API | Event driven |
| --- | --- | --- |
| AC or battery | GUID\_ACDC\_POWER\_SOURCE through RegisterPowerSettingNotification \[D\] | Yes |
| Battery percentage | GUID\_BATTERY\_PERCENTAGE\_REMAINING \[D\] | Yes |
| Energy Saver | GUID\_POWER\_SAVING\_STATUS \[D\] | Yes |
| Display on, off, dimmed | GUID\_CONSOLE\_DISPLAY\_STATE \[D\] | Yes |
| Lock, unlock, remote session | WTS session notifications \[D\] | Yes |
| Suspend and resume | WM\_POWERBROADCAST \[D\] | Yes |
| Fullscreen or busy application | SHQueryUserNotificationState plus a foreground-window-covers-monitor test, re-evaluated on a foreground-change WinEvent hook \[D\] | Yes, evaluated on events |
| Monitor changes | WM\_DISPLAYCHANGE, device notifications \[D\] | Yes |
| User idle | GetLastInputInfo at a slow interval, only while an idle rule is enabled | No (low-rate poll) |

The power-setting notification handle must be unregistered on shutdown, and it needs a window or service handle, so the Agent owns a message-only window. Windows App SDK also exposes power management events \[V, it is listed as available in the stable channel feature table\]; the Agent uses plain Win32 so it does not depend on the WinUI stack.

Per-monitor display-off is not generally distinguishable from system display-off. Treat display state as system-wide and handle disconnected monitors through the monitor diff \[A, T-26\].

### 8.2 Profiles

| Profile | FPS target | Resolution scale | Notes |
| --- | --- | --- | --- |
| Performance | Up to 60, or the user limit, capped at the monitor refresh rate | 1.0 | Default on AC. |
| Balanced | About 30 | 1.0 | Default on battery. |
| Balanced-Lite | About 30 | 0.75 | Used for the optional reduction band below 50 percent. |
| Eco | About 15 | 0.75 | Energy Saver and below 25 percent. |
| Ultra Eco | About 5 | 0.5 | Variants only, otherwise Paused with poster. |
| Suspended | 0 | n/a | No rendering, no frame callbacks. |

All are targets, not guarantees, and all thresholds are user-configurable.

### 8.3 Precedence

Hard suspension rules are evaluated first and cannot be raised by later rules. That is how a connected charger can never override a fullscreen pause.

```
Decide(state, settings, monitor):
  # hard suspend rules, in order
  if state.systemSuspending or state.sessionLocked or state.remoteSession: return Suspended
  if state.displayOff: return Suspended
  if settings.manualPause: return Suspended
  if state.foregroundBusy[monitor] and settings.pauseOnFullscreen: return Suspended
  # caps
  cap = Performance
  if state.onBattery:
      if state.batteryPct < settings.pauseBelow: return Suspended
      cap = min(cap, Balanced)
      if state.batteryPct < settings.ecoBelow: cap = min(cap, Eco)
      elif state.batteryPct < settings.reduceBelow: cap = min(cap, BalancedLite)
  if state.energySaver: cap = min(cap, Eco)
  cap = min(cap, wallpaper.ceiling, monitor.ceiling)
  return cap
```

Defaults: reduceBelow 50, ecoBelow 25, pauseBelow 15, pauseOnFullscreen on.

**Hysteresis and dwell.** Battery thresholds use a 3 point dead band (enter Eco below 25, leave at 28 or above; enter Suspended below 15, leave at 18 or above). Plugging in removes the battery rules immediately. Time debounce: lock, unlock, display and resume transitions apply at once; fullscreen exit waits 500 ms; downgrades wait 2 s; battery-driven upgrades wait 10 s. Foreground fullscreen detection ignores brief focus flips such as Alt+Tab.

### 8.4 Process-level efficiency (large win on your hardware)

The Core Ultra platform is a hybrid CPU. Windows lets a process opt into efficiency QoS through the process power throttling information \[D\]; set this on renderers in Eco and Ultra Eco and always on the Agent, plus below-normal thread priority. On laptops with a discrete GPU, create the D3D device on the minimum-power adapter through the GPU preference enumeration \[D\], so a wallpaper never wakes a discrete GPU. Set GPU thread priority low so the wallpaper yields to foreground apps \[D, effect measured in S-07\]. For a hard CPU ceiling, a job object CPU rate cap exists \[D\] but can cause stutter, so it is an advanced opt-in. There is no equivalent hard GPU cap for ordinary applications, so all GPU budgets remain soft targets.

### 8.5 Feedback quality controller

Per session, once per second, from cheap renderer-internal signals: frame-time p95, missed-present ratio, GPU timestamp query time, process CPU time. System GPU engine counters through PDH are sampled only while the Performance Center is open or in benchmark mode, to avoid the monitor costing what it measures.

```mermaid
stateDiagram-v2
  [*] --> Hold
  Hold --> Degrade: over budget 3 windows in a row
  Degrade --> Observe: one knob stepped down
  Observe --> Degrade: no improvement, next knob
  Observe --> Hold: improved
  Hold --> Recover: stable 30 s with headroom
  Recover --> Hold: one knob stepped up
  Recover --> Degrade: regression within cooldown
```

Quality knobs by engine: Video (variant, present-skip), Web (rasterization scale, fps wrapper, package hint), 3D (render scale, shadow tier, particle density, LOD bias). Max one change per 10 seconds, exponential back-off per knob to prevent oscillation. Learned ceilings are stored per wallpaper, monitor and profile. One wallpaper never inherits another's settings.

## 9. Smart wallpaper analyzer

Runs at import (cheap pass) and lazily at first apply (full pass). Output is JSON in the file record.

| Input | Method |
| --- | --- |
| Real file type | Magic-byte table (JPEG, PNG, BMP, GIF, RIFF WEBP, ISO BMFF ftyp, EBML for WebM, glTF binary magic, ZIP for packages). Extension is only a hint. |
| Images | WIC: dimensions, DPI, alpha, frame count. |
| Video | Media Foundation source attributes: codec subtype, resolution, frame rate, duration, bitrate, audio streams, plus a hardware-decode capability check on the active adapter. |
| GIF | Frame count, delays, estimated texture memory. |
| GLB | Parse header and JSON chunk: meshes, materials, textures, animations, estimated triangles; reject external URI references that escape the package. |
| Package | Manifest schema validation (section 15). |

Resource class (Low, Medium, High) is computed from real metadata: pixel rate (width x height x fps), hardware decodability, codec complexity, audio presence, and for 3D the triangle and texture estimates. File size alone is never used. The first version is provisional. After a few seconds of real playback, the measured class from renderer telemetry replaces it and is stored with a source flag provisional or measured. The numeric thresholds are left to be calibrated in Phase 4 on the dev machine; I am deliberately not inventing them here.

Every wallpaper gets a recommendation list, for example: create a 30 fps variant; downscale to the monitor resolution; this codec has no hardware decode here, transcode to H.264.

## 10. GPU and resource optimization architecture

| Feature in your list | Mechanism | Phase |
| --- | --- | --- |
| Adaptive FPS | Section 8 profiles plus present pacing | 3 |
| Adaptive rendering resolution | Render scale target or WebView rasterization scale | 7 |
| Smart GPU scheduling | Minimum-power adapter, low GPU thread priority | 3 |
| Hardware video decoding | DXVA through Media Foundation, capability check | 2 |
| Resource budget (soft) | cpuBudget and gpuBudget feed the controller; labelled soft in the UI | 7 |
| Memory allocation | Fixed surface ring, LRU texture cache with a byte budget, no unbounded caches | 6 |
| Texture caching | LRU keyed by content hash | 6 |
| Lazy engine initialization | Renderer starts only when needed; engine modules delay-loaded | 2 |
| Instant Freeze | Stop presenting, pause decoder, hide and suspend WebView; call the DXGI Trim API on long suspension to release memory \[D\] | 2 |
| Smart Resume | Keep device and decoder warm for a short grace period, then release | 3 |
| Gaming Mode | Fullscreen and busy-app detection, configurable allow and deny lists | 3 |
| Focus Mode | Optional pause while any window is maximized on that monitor | 3 |
| Audio management | Muted default, WASAPI session volume, mute off-desktop | 3 |
| Battery Saver Mode | Profile ceiling driven by Energy Saver | 3 |
| Multi-monitor optimization | Shared decoder for duplicate and span; independent profiles | 8 |
| Wallpaper-specific settings | Per-wallpaper ceiling and knob state in the database | 7 |
| Automatic quality reduction | Controller in 8.5 | 7 |
| Rendering suspension | Suspended profile | 2 |
| Crash recovery | Supervisor with attempt budget | 2 |
| Resource analytics | Local performance\_observations table, user-viewable and clearable | 7 |

## 11. Multi-monitor system

- **Identity:** monitor device path from IDesktopWallpaper, with friendly names from the display configuration API \[D\]. Never use enumeration order as identity.
- **Modes:** per-monitor wallpaper, duplicate, and span. Span uses one decoder and one renderer window per monitor, each presenting its slice of the virtual canvas by GPU copy; no per-monitor decode.
- **Independent settings:** FPS ceiling, quality profile and pause rules per monitor.
- **Hot-plug and resolution changes:** the Agent diffs the old and new monitor sets. Added monitors start sessions; removed monitors stop only their sessions; a resolution or DPI change resizes the swap chain in place. Unaffected sessions are never restarted.
- **Mixed refresh rates:** compute the present interval per monitor.
- **Laptop lid close with external display, RDP and docking** are explicit test cases (T-20 to T-26).

## 12. Online browser and download manager

### 12.1 Browser architecture

The browser lives in NOVA.App because the UI owns it. Each tab is a WebView2 control sharing one environment with a persistent user data folder under the NOVA app data directory (`%LOCALAPPDATA%/NOVA Live/webview2/browser`). Web wallpapers use a separate, non-persistent user data folder so wallpaper content can never see browsing cookies.

| Concern | Design |
| --- | --- |
| Tabs | WinUI TabView, default limit 8. Background tabs are suspended through the WebView2 suspend method \[D\]. Optional Private tab using an in-private environment \[D\]. |
| Address bar and navigation | Back, forward, reload, stop, progress from navigation events. Only http and https are navigable; file, ms-\* and other custom schemes are cancelled in NavigationStarting. |
| Favicons | WebView2 favicon changed event and favicon retrieval \[D\], cached to disk for the website tiles. |
| History | Own table with URL, title and time. Local only, user-clearable, and can be turned off. Not synced anywhere. |
| New windows | Intercept new-window requests and open them as NOVA tabs. |
| Permissions | Deny camera, microphone, geolocation and notifications by default. Autofill and password saving disabled by default. |
| **No host bridge on remote pages** | Never add host objects or web-message handlers to tabs that load third-party sites. Untrusted pages get no path into NOVA code. |
| External fallback | Every tab has Open in external browser. Some sites with bot protection or sign-in rules may refuse embedded browsers; NOVA says so plainly instead of promising compatibility. |

**Website directory.** Tiles for Pexels, Pixabay, Wikimedia Commons, Openverse and Poly Haven ship as editable defaults. These are shortcuts, not integrations: no API, no scraping, no automated bulk fetching. Users can add, edit, reorder, hide and remove tiles. Each tile may carry a licence hint (for example a link to the site's licence page) that is displayed as a hint, never asserted as the licence of a specific file.

### 12.2 Download pipeline

WebView2 exposes DownloadStarting, with a download operation object that reports bytes received, total bytes, state, interrupt reason, MIME type, content disposition, result file path, and supports pause, resume and cancel \[V\]. NOVA builds on exactly these.

```mermaid
stateDiagram-v2
  [*] --> Detected: DownloadStarting
  Detected --> Rejected: policy fails
  Detected --> Downloading: accepted
  Downloading --> Paused
  Paused --> Downloading
  Downloading --> Interrupted
  Interrupted --> Downloading: auto resume or retry
  Interrupted --> Failed: attempts exhausted
  Downloading --> Cancelled
  Downloading --> Verifying: completed
  Verifying --> Quarantined: signature or policy fails
  Verifying --> Finalizing: ok
  Finalizing --> Completed: atomic move and DB commit
  Finalizing --> Failed: disk or I/O error
  Completed --> [*]
```

Step by step:

1. **Detect.** In the DownloadStarting handler take a deferral, read URI, MIME type, content disposition and expected size, and set the handled flag so the default dialog does not appear.
2. **Policy check before a byte is written.** Reject executables and script types by extension and by declared MIME type (exe, msi, bat, cmd, ps1, vbs, js, lnk, scr, dll, jar and similar). Accept images, video, GIF, glb, gltf, .nova, and zip archives for inspection. Unknown types are accepted into quarantine for analysis. Check expected size against a configurable cap and against free disk space. The cap defaults are proposals to be tuned: a prompt above 1 GB and a hard cap of 4 GB.
3. **Destination.** Set the result file path to a staging folder **on the library volume** (`<Library>/Downloads/.incomplete/<guid>/`), with a sanitized file name: strip path separators and control characters, reject reserved device names, cap the length, and remove trailing dots and spaces. Staging on the same volume is what makes the final move an atomic rename.
4. **Track.** Subscribe to bytes received and state changes. Update the UI at most about four times a second; compute speed from a moving window and say unavailable when the server gives no length. Pause, resume and cancel map to the operation methods. Resume works only where the operation reports it can \[V\].
5. **Verify.** Size matches expected when known; real signature checked by the Analyzer (the declared MIME type is never trusted); SHA-256 computed; duplicate lookup by hash; archives inspected under the limits in section 16.
6. **Finalize.** Move to the final library path, write database rows in one transaction, record a pending-operation journal entry first so a crash between move and commit is reconciled at next start. Increment unread count, raise a toast with Set as Wallpaper and Show in Library actions.

**Resume after app restart.** Operation objects do not survive a process restart \[A, S-11\]. After a restart an interrupted download becomes Failed with a Retry action. Retry navigates a hidden tab to the original URL to trigger a new download event, which works for plain links and fails for expiring signed URLs. NOVA states which case applies instead of implying every download can be resumed.

### 12.3 What cannot be intercepted, and the fallbacks

| Case | Why | Fallback |
| --- | --- | --- |
| Saves through the File System Access API (showSaveFilePicker) | Does not go through the download pipeline \[A, T-12\] | Manual import or watched folder |
| Some blob and data URL downloads | Anchor-triggered ones normally go through the pipeline, others may not \[A, T-11\] | Same |
| Streaming or DRM video | Not a file download, and NOVA will not attempt to capture it | Not supported |
| Magnet and torrent links, custom schemes | Blocked schemes | Open externally if the user chooses |
| Sites refusing embedded browsers | Bot protection | Open in external browser, then import |

Import fallbacks: Import files and drag-and-drop with the same verification pipeline, and an opt-in watched folder (for example the user's Windows Downloads folder). The watched folder only picks up new files of supported types after the user opts in and chooses move or copy; the default prompt explains that move avoids duplicates but changes that folder.

### 12.4 Unread badge and notifications

A per-row unread flag drives an InfoBadge on the Downloads navigation item. Opening the page marks items read once they have been visible for about a second. Completion notifications use Windows App SDK app notifications \[D\]; when the app is focused, an in-app InfoBar is used instead.

### 12.5 Source and licence metadata

For every download NOVA stores source page URL, file URL, domain and time automatically. Creator and licence are filled only from what is known: a site-level hint, or what the user enters. Each row carries a licence status of unknown, site hint, user entered or verified package, so the UI never presents a guess as a fact. NOVA does not scrape pages for licence text.

## 13. Local library, storage and database

### 13.1 Folder layout

User library (chosen at first launch, never inside the install directory):

- `Downloads/` files acquired through the browser, with subfolders per source domain
- `Images/`, `Videos/`, `Animated/`, `Interactive/`, `Models/` manually imported files
- `Thumbnails/` generated previews
- `Quarantine/` files that failed verification, never opened by an engine
- `.nova/metadata.json` rolling metadata export, so source and licence data survive database loss or travel with the library
- `nova-library.json` marker with library GUID and layout version

Folder equals acquisition origin; category comes from the database kind. A file lives in exactly one place, which avoids duplicate copies. Application data (`%LOCALAPPDATA%/NOVA Live/`) holds `nova.db`, logs, cache, temp, WebView2 profiles and database backups.

### 13.2 Consistency rules

- Paths in the database are relative to the library root, so changing drive means changing one root value.
- Quick check at startup (existence, size, modified time) marks files present, missing or changed; full hashing is lazy and runs when idle.
- Locate missing matches by SHA-256 so a moved file is re-linked without losing metadata.
- Library move is copy, verify by hash, switch root, then delete old copies only after explicit confirmation, journaled so it can resume.
- Updates and uninstall never touch the library. Uninstall asks only about app data.
- Deleting a wallpaper offers Remove from library and Delete file as separate choices.

### 13.3 SQLite schema (initial migration)

```sql
PRAGMA foreign_keys = ON;
PRAGMA journal_mode = WAL;
PRAGMA busy_timeout = 5000;

CREATE TABLE library_roots (
  id INTEGER PRIMARY KEY,
  path TEXT NOT NULL,
  library_guid TEXT NOT NULL UNIQUE,
  is_active INTEGER NOT NULL DEFAULT 1
);

CREATE TABLE engines (
  id TEXT PRIMARY KEY,                 -- static, video, gif, web, native3d
  display_name TEXT NOT NULL,
  min_contract_version INTEGER NOT NULL
);

CREATE TABLE wallpapers (
  id INTEGER PRIMARY KEY,
  uid TEXT NOT NULL UNIQUE,            -- stable GUID across rebuilds
  title TEXT NOT NULL,
  kind TEXT NOT NULL CHECK (kind IN ('image','video','animated','interactive','model')),
  engine_id TEXT NOT NULL REFERENCES engines(id),
  resource_class TEXT CHECK (resource_class IN ('low','medium','high')),
  resource_class_source TEXT CHECK (resource_class_source IN ('provisional','measured')),
  imported_at TEXT NOT NULL,
  last_applied_at TEXT,
  removed_at TEXT
);
CREATE INDEX ix_wallpapers_kind ON wallpapers(kind) WHERE removed_at IS NULL;
CREATE INDEX ix_wallpapers_applied ON wallpapers(last_applied_at DESC);

CREATE TABLE wallpaper_files (
  id INTEGER PRIMARY KEY,
  wallpaper_id INTEGER NOT NULL REFERENCES wallpapers(id) ON DELETE CASCADE,
  role TEXT NOT NULL CHECK (role IN ('original','variant','depth_map','poster','thumbnail','package')),
  variant_of INTEGER REFERENCES wallpaper_files(id) ON DELETE CASCADE,
  rel_path TEXT NOT NULL,
  sha256 TEXT NOT NULL,
  size_bytes INTEGER NOT NULL,
  mtime_utc TEXT,
  mime TEXT, width INTEGER, height INTEGER,
  fps_num INTEGER, fps_den INTEGER, duration_ms INTEGER,
  codec TEXT, has_audio INTEGER, bitrate INTEGER,
  analysis_json TEXT,
  status TEXT NOT NULL DEFAULT 'present' CHECK (status IN ('present','missing','changed','quarantined'))
);
CREATE UNIQUE INDEX ux_files_original_hash ON wallpaper_files(sha256) WHERE role = 'original';
CREATE INDEX ix_files_wallpaper ON wallpaper_files(wallpaper_id);
CREATE INDEX ix_files_status ON wallpaper_files(status) WHERE status <> 'present';

CREATE TABLE wallpaper_sources (
  wallpaper_id INTEGER PRIMARY KEY REFERENCES wallpapers(id) ON DELETE CASCADE,
  acquired_via TEXT NOT NULL CHECK (acquired_via IN ('browser','manual_import','watched_folder','catalogue','package')),
  file_url TEXT, page_url TEXT, site_domain TEXT,
  creator TEXT, creator_url TEXT,
  licence_name TEXT, licence_url TEXT, attribution_text TEXT,
  licence_status TEXT NOT NULL DEFAULT 'unknown' CHECK (licence_status IN ('unknown','site_hint','user_entered','verified_package'))
);

CREATE TABLE websites (
  id INTEGER PRIMARY KEY,
  name TEXT NOT NULL,
  url TEXT NOT NULL UNIQUE,
  favicon_path TEXT,
  licence_hint_url TEXT,
  sort_order INTEGER NOT NULL DEFAULT 0,
  is_builtin INTEGER NOT NULL DEFAULT 0,
  hidden INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE browser_history (
  id INTEGER PRIMARY KEY,
  url TEXT NOT NULL, title TEXT,
  visited_at TEXT NOT NULL,
  website_id INTEGER REFERENCES websites(id) ON DELETE SET NULL
);
CREATE INDEX ix_history_time ON browser_history(visited_at DESC);

CREATE TABLE downloads (
  id INTEGER PRIMARY KEY,
  uid TEXT NOT NULL UNIQUE,
  url TEXT NOT NULL, page_url TEXT, file_name TEXT NOT NULL,
  staging_path TEXT,
  state TEXT NOT NULL CHECK (state IN ('detected','downloading','paused','interrupted','verifying','quarantined','finalizing','completed','failed','cancelled','rejected')),
  bytes_received INTEGER NOT NULL DEFAULT 0,
  total_bytes INTEGER,
  mime TEXT, sha256 TEXT,
  interrupt_reason TEXT, error_code TEXT,
  started_at TEXT NOT NULL, completed_at TEXT,
  is_unread INTEGER NOT NULL DEFAULT 0,
  website_id INTEGER REFERENCES websites(id) ON DELETE SET NULL,
  wallpaper_id INTEGER REFERENCES wallpapers(id) ON DELETE SET NULL
);
CREATE INDEX ix_downloads_state ON downloads(state);
CREATE INDEX ix_downloads_unread ON downloads(is_unread) WHERE is_unread = 1;

CREATE TABLE favorites (
  wallpaper_id INTEGER PRIMARY KEY REFERENCES wallpapers(id) ON DELETE CASCADE,
  added_at TEXT NOT NULL
);

CREATE TABLE collections (
  id INTEGER PRIMARY KEY,
  name TEXT NOT NULL UNIQUE,
  kind TEXT NOT NULL DEFAULT 'manual' CHECK (kind IN ('manual','playlist')),
  created_at TEXT NOT NULL
);
CREATE TABLE collection_items (
  collection_id INTEGER NOT NULL REFERENCES collections(id) ON DELETE CASCADE,
  wallpaper_id INTEGER NOT NULL REFERENCES wallpapers(id) ON DELETE CASCADE,
  position INTEGER NOT NULL,
  PRIMARY KEY (collection_id, wallpaper_id)
);

CREATE TABLE power_profiles (
  id TEXT PRIMARY KEY,                  -- performance, balanced, balanced_lite, eco, ultra_eco, suspended
  fps_target INTEGER NOT NULL,
  resolution_scale REAL NOT NULL,
  audio_allowed INTEGER NOT NULL,
  is_builtin INTEGER NOT NULL DEFAULT 1
);

CREATE TABLE monitor_profiles (
  monitor_key TEXT PRIMARY KEY,         -- monitor device path
  friendly_name TEXT,
  last_seen_at TEXT,
  ceiling_profile TEXT REFERENCES power_profiles(id),
  fps_limit INTEGER,
  pause_on_fullscreen INTEGER NOT NULL DEFAULT 1
);

CREATE TABLE monitor_assignments (
  monitor_key TEXT PRIMARY KEY REFERENCES monitor_profiles(monitor_key) ON DELETE CASCADE,
  wallpaper_id INTEGER REFERENCES wallpapers(id) ON DELETE SET NULL,
  mode TEXT NOT NULL DEFAULT 'single' CHECK (mode IN ('single','duplicate','span')),
  original_wallpaper_path TEXT,         -- for fallback L3 restore
  applied_at TEXT
);

CREATE TABLE wallpaper_settings (
  wallpaper_id INTEGER NOT NULL REFERENCES wallpapers(id) ON DELETE CASCADE,
  scope TEXT NOT NULL,                  -- 'global' or a monitor_key
  key TEXT NOT NULL,
  value_json TEXT NOT NULL,
  PRIMARY KEY (wallpaper_id, scope, key)
);

CREATE TABLE performance_observations (
  id INTEGER PRIMARY KEY,
  wallpaper_id INTEGER REFERENCES wallpapers(id) ON DELETE CASCADE,
  monitor_key TEXT, engine_id TEXT, profile_id TEXT,
  observed_at TEXT NOT NULL, duration_s INTEGER NOT NULL,
  power_source TEXT CHECK (power_source IN ('ac','battery','unknown')),
  cpu_pct_avg REAL, gpu3d_pct_avg REAL, gpu_decode_pct_avg REAL,   -- NULL when not measurable
  working_set_mb REAL, private_mb REAL,
  fps_avg REAL, frame_time_p95_ms REAL
);
CREATE INDEX ix_perf_wallpaper_time ON performance_observations(wallpaper_id, observed_at DESC);

CREATE TABLE user_preferences (
  key TEXT PRIMARY KEY,
  value_json TEXT NOT NULL
);

CREATE TABLE pending_ops (               -- crash-recovery journal
  id INTEGER PRIMARY KEY,
  kind TEXT NOT NULL,                    -- finalize_download, move_library, delete_file
  payload_json TEXT NOT NULL,
  created_at TEXT NOT NULL
);
```

Notes: unmeasurable metrics are stored as NULL, never as zero, so the Performance Center can display unavailable honestly. Observations are capped by age (default 90 days) and row count, and are user-clearable.

### 13.4 Migrations, backup and recovery

- Forward-only numbered SQL scripts embedded in the app, version tracked with PRAGMA user\_version, each migration in one transaction.
- Before any migration, take a backup with VACUUM INTO into `backups/` (keep 5). The app refuses to open a database newer than itself.
- Whichever process starts first migrates under an exclusive transaction; the other retries on busy.
- Both App and Agent use WAL with short transactions. The native renderer never touches the database; it receives everything over IPC.
- An unclean-shutdown flag triggers a quick integrity check on next start. If corrupt: restore the newest backup, then reconcile against files; if no backup, rebuild the index by scanning the library and rehydrating source and licence data from `.nova/metadata.json`.
- Metadata export and import (JSON) is a user feature in Settings.

## 14. IPC contract specification

| Aspect | Decision |
| --- | --- |
| Transport | Named pipes. App to Agent: one per user session. Agent to each renderer: one per session id. |
| Security | Server created with first-instance flag to prevent name squatting; remote clients rejected; DACL limited to the current user; peer process identity verified from the pipe client process id and image path. |
| Framing | 4-byte little-endian length, then UTF-8 JSON, maximum 1 MiB per message. |
| Envelope | version, id, replyTo, type, timestamp, body. Unknown fields are ignored; unknown message types get an error reply. |
| Versioning | Hello exchanges min and max supported contract version. Additive changes bump minor; breaking changes bump major and require both sides to negotiate. |
| Liveness | Renderer heartbeat every 2 s; three misses means Recovering. Telemetry at 1 Hz, off unless subscribed. |
| Orphan protection | A renderer that loses its Agent pipe exits after a 30 s grace period. |
| Single source of truth | JSON Schema files in `contracts/` generate C# records and C++ structs with a small script (Phase 1). Golden JSON fixtures are used in contract tests on both sides. |

Why not gRPC, COM or shared memory: message rates are tiny, the dependency weight is real, and there is no frame data on the pipe.

### 14.1 Messages

| Direction | Message | Purpose |
| --- | --- | --- |
| App to Agent | SetWallpaper(wallpaperId, monitorIds, mode) | Unified apply |
| App to Agent | StopWallpaper(monitorIds), ManualPause(bool), GetStatus, SubscribeEvents, ApplySettings | Control |
| Agent to App | SessionStateChanged, ProfileChanged(reason), Metrics, Error | Events |
| Agent to Renderer | Load(path, engine, params, budget), SetBudget, Pause, Resume, Reattach, Shutdown | Control |
| Renderer to Agent | Hello(capabilities), ShellAttachResult, FirstFrame, Heartbeat, Telemetry, Error | Status |

RenderBudget carries an epoch so stale updates are ignored:

```json
{
  'type': 'SetBudget',
  'body': { 'epoch': 42, 'fpsCap': 15, 'scale': 0.75, 'audio': false, 'paused': false,
            'reason': ['battery_below_25'] }
}
```

Error codes are an enumerated set (for example UNSUPPORTED\_CODEC, ATTACH\_FAILED, DECODER\_INIT\_FAILED, DEVICE\_LOST, PACKAGE\_INVALID) mapped to user-facing text in one place.

C# interface sketch for the App side:

```csharp
public interface IAgentClient
{
    Task<ApplyResult> SetWallpaperAsync(Guid wallpaperUid, IReadOnlyList<string> monitorKeys, ApplyMode mode, CancellationToken ct);
    Task StopWallpaperAsync(IReadOnlyList<string> monitorKeys, CancellationToken ct);
    IAsyncEnumerable<AgentEvent> SubscribeAsync(CancellationToken ct);
    Task<StatusSnapshot> GetStatusAsync(CancellationToken ct);
}
```

## 15. Package format (.nova) and Wallpaper Studio

A .nova file is a ZIP with `manifest.json` at its root.

```json
{
  'schema': 1,
  'id': 'com.example.aurora-field',
  'name': 'Aurora Field',
  'version': '1.0.0',
  'engine': 'web',
  'entry': 'index.html',
  'assets': [ { 'path': 'index.html', 'sha256': '...' }, { 'path': 'scene.glb', 'sha256': '...' } ],
  'features': ['pointer', 'audioSpectrum', 'profileHints'],
  'minEngineVersion': '1.0',
  'recommendedProfile': 'balanced',
  'permissions': { 'audioSpectrum': false, 'network': [], 'pointer': true },
  'poster': 'poster.png',
  'source': 'https://example.com/aurora',
  'creator': 'Name',
  'licence': { 'name': 'CC-BY-4.0', 'url': 'https://creativecommons.org/licenses/by/4.0/' }
}
```

Validation on import, in order, with failures going to quarantine:

1. Size and entry count limits; compression-ratio limit against decompression bombs.
2. Path rules: reject absolute paths, drive letters, parent-directory segments, backslash tricks, alternate data stream colons, reserved device names, symlinks and duplicate names after normalization.
3. Extension allowlist (html, js, css, json, png, jpg, webp, glb, gltf, bin, mp4, webm, woff2, a limited svg policy). No executables, no scripts outside the web sandbox.
4. Every asset's SHA-256 must match the manifest.
5. Manifest schema validation and engine version check.
6. Permissions are shown to the user and need consent at first apply; defaults are none.

Runtime sandbox: virtual host mapping, default-deny network, a content security policy added by the host (script from package only), no host objects beyond window.nova, and no access to files outside the package. Packages cannot read personal files by construction.

**Studio (Phase 8).** Template-driven, not a general scripting IDE: recipes such as parallax image, video with clock widget, particle field, and GLB viewer generate packages from vetted NOVA templates, so exported output is safe by construction. Features: import assets, configure colours, clock and date widgets, pointer interaction, per-package power hints, live preview in the Web engine, export and import of .nova. Community packages remain consent-gated.

## 16. Security, privacy and reliability

| Threat | Control |
| --- | --- |
| Malicious website content in the browser | WebView2 sandbox, http and https only, permissions denied, no host bridge, autofill off, private tab option. |
| Disguised executable download | Pre-download policy on extension and MIME, post-download signature check, quarantine folder never opened by engines, no execution of downloads by default. |
| Archive attacks | Path traversal rejection, ratio and size and entry limits, no nested archive recursion past one level, extraction to staging then verification. |
| Malicious package | Section 15 validation, sandboxed runtime, explicit consent. |
| Malformed media crashing a decoder | Decoding happens in the renderer process, so a crash is contained and handled by the supervisor; poster frame prevents a blank desktop. Run renderers un-elevated and apply process mitigation policies that do not break graphics (strict handle checks, image-load restrictions) \[D, T-40\]. |
| Local process abusing IPC | Per-user DACL, first-instance pipe creation, peer verification, size limits, strict schema validation, no command execution messages. |
| DLL hijacking | Restrict default DLL search directories at startup, install directory writable only by installer, MSIX package containment. |
| Telemetry and privacy | Local only. Diagnostic bundle excludes browsing history by default and redacts user names and paths. No analytics SDK. |
| Secrets | NOVA stores no credentials. Browser credential autofill is off by default. |

**Reliability design.** Supervisor with a restart budget (3 attempts per 60 seconds), heartbeat watchdog, poster-frame invariant, single-instance enforcement for App and Agent, crash dumps written locally through an in-process handler with a user-controlled opt-in to include them in a bundle \[D\], structured logs with rotation, resource cleanup on shutdown (unregister power notifications, release devices, remove window hooks), orphan-renderer self-exit, and safe shutdown that restores the poster frame. Never auto-update the library; never delete user files without an explicit confirmation.

## 17. UI/UX design system and screen specifications

### 17.1 Design principles and tokens

The app must look native to Windows 11 and cost almost nothing while idle. That means using WinUI 3 theme resources instead of custom-drawn chrome, so Fluent behaviour (theme switching, high contrast, accent colour, focus visuals) comes for free.

| Token group | Specification |
| --- | --- |
| Window material | Mica backdrop for the main window; no acrylic on large surfaces; no custom blur layers. |
| Colour | Always theme resources (card background, text fill, stroke, accent). One accent: the system accent. Semantic status colours (success, caution, critical) from system resources. No hardcoded hex values in views, so light, dark and high-contrast all work. |
| Typography | Segoe UI Variable through the WinUI type ramp: Caption 12, Body 14, Body Strong 14, Subtitle 20, Title 28, Display 40 (only on Home branding). |
| Spacing | 4 px base grid: 4, 8, 12, 16, 24, 32, 48. Page margin 24 (compact 16). |
| Shape | Control radius 4, card and overlay radius 8. Thumbnail cards use 8. |
| Elevation | Card stroke plus subtle shadow only on hover and flyouts. |
| Icons | Segoe Fluent Icons glyphs (vector, DPI-safe). |
| Motion | 83 to 250 ms, ease-out, used for navigation transitions, flyouts and one connected animation from thumbnail to detail. Respect the system animations setting \[D\]. No looping or decorative animation anywhere. |
| Density | Library grid: 3 sizes (compact, comfortable, large). Responsive breakpoints: under 640 px compact navigation (icons only), 640 to 1007 collapsed, 1008 and up expanded. |
| Images | Thumbnails decoded at display size, never full resolution. Virtualized grid. Memory-capped thumbnail cache. |

**UI cost rules.** Video thumbnails never auto-play in grids. A hover preview plays at most one clip at a time, muted, capped at a few seconds, and stops on leave. When the window is minimized or hidden the UI does no work. The Performance Center samples only while visible.

**Accessibility.** Every interactive control has an automation name; download progress uses throttled live-region announcements (not every tick); full keyboard reach with visible focus; access keys for primary actions; contrast verified in both themes and high contrast; layouts tested at 200 percent text scaling and 100 to 250 percent display scaling.

**Global shortcuts (in-app):** Ctrl+L focus address bar, Ctrl+T new tab, Ctrl+W close tab, Ctrl+F search library, Ctrl+Shift+D open Downloads, Alt+Left and Alt+Right browser back and forward, Ctrl+Enter Set as Wallpaper on the selected item, Space pause or resume current wallpaper, F5 reload, Del remove (with confirmation).

### 17.2 Navigation

NavigationView on the left. Top items: Home, Online, Downloads (InfoBadge for unread completed downloads), My Library, Favorites. Footer items: Performance Center, Settings, About and Diagnostics. A global search box searches the library and website tiles; in the browser it becomes the address bar.

### 17.3 Screen specifications

| # | Screen | Layout and components | Empty, loading, error states | Keyboard and accessibility |
| --- | --- | --- | --- | --- |
| 1 | First launch and onboarding | Four steps in a centred card: Welcome (what NOVA does, no account needed), Library location, Power preference, Samples. Back and Next, progress dots. | Missing disk space and invalid folder shown inline with a fix suggestion. Skip allowed on samples. | Enter advances, Esc cancels with confirmation. |
| 2 | Library location | Folder picker, drive free-space bar, estimated needs, warning if the folder is on the system drive with low space. Changeable later in Settings. | Not writable, network drive and path-too-long errors with plain text. | Picker is the standard system dialog. |
| 3 | Home dashboard | Header with NOVA branding and search. Row: Website directory tiles. Rows: Recently applied, Recently added, Featured samples, optional Collections. Right-top status chips: current power profile and power source. Quick link to Downloads. | No library yet: friendly prompt to import or browse. Offline: tiles still open, featured rows use local samples. | Rows are keyboard-scrollable lists; tiles have names. |
| 4 | Online website directory | Grid of square tiles with favicon, name, domain. Add website tile at the end. Context menu: Open, Open externally, Edit, Hide, Remove. | No custom sites: only defaults. Invalid URL: inline validation. | Arrow-key navigation across tiles. |
| 5 | Built-in browser | Tab strip, address bar, back, forward, reload or stop, progress bar, favicon, Open externally, downloads mini-flyout. | Navigation failure page with Retry and Open externally; certificate errors use the engine's warning page, never auto-bypassed. | Standard browser shortcuts. |
| 6 | Downloads | List with thumbnail or file icon, name, source domain, progress bar, size, speed, state, actions (Pause, Resume, Cancel, Retry, Set as Wallpaper, Show in Library, Remove entry). Filters: All, Active, Completed, Failed. | Empty: explain how downloads are captured and the import fallbacks. Failed rows show the reason and fix. | Live-region announcements throttled. |
| 7 | Download notifications | Windows toast with Set as Wallpaper and Show in Library actions; in-app InfoBar when focused; badge on the Downloads item. | Toast suppressed in focus assist: badge still increments. | Toast content is plain text with clear action labels. |
| 8 | My Library | Category pivot (Images, Videos, Animated, Interactive, 3D, Favorites, Recently applied, Imported, Downloads). Grid or list toggle, sort, filters for format, resolution and resource class, search. Card shows thumbnail, name, format badge, resolution, size. | Missing files shown with a warning badge and Locate action. Loading shows skeleton cards. | Multi-select with Shift and Ctrl; context menu mirrors toolbar. |
| 9 | Wallpaper details | Large preview, metadata panel (name, format, resolution, FPS, size, source, creator, licence and licence status, category, engine, resource class and whether provisional or measured, quality profiles, supported monitors). Actions: Set as Wallpaper, Favorite, Optimize, Remove, View original source. | Unknown licence displays Unknown, never a guess. | Actions reachable in a logical tab order. |
| 10 | Wallpaper preview | Preview inside NOVA using the same engine in a window, with a profile selector so users see how Eco looks before applying. | Preview limited to one active at a time. | Esc closes. |
| 11 | Set as Wallpaper workflow | One button whose label progresses: Set as Wallpaper, Downloading with percent, Preparing, Applying, Applied. With more than one monitor a flyout offers This monitor, Each monitor, All monitors (duplicate), Span. Never a blocking modal. | Errors in plain language, for example: This file uses AV1, which this PC cannot decode. Install the free Windows AV1 extension or create an H.264 copy with Optimize. | Result announced to screen readers. |
| 12 | Performance Center | Cards: NOVA CPU, NOVA GPU 3D, NOVA GPU Video Decode, memory (working set and private), render FPS and frame time, battery level, power source, active profile and why, current engine, suspension state. A switch separates NOVA process values from total system values. Sparklines over the last few minutes. | A metric that cannot be read shows Unavailable with a tooltip explaining why. Never zero or estimated values. | Values have text equivalents to charts. |
| 13 | Battery settings | Threshold table (reduce below, Eco below, pause below, Energy Saver rule), profile editor (fps, scale, audio), dead-band and dwell displayed, and a live line: Right now: Balanced, because the PC is on battery at 62 percent. Reset to defaults. | Desktop PC with no battery: battery rules shown as not applicable. | Numeric inputs with validation. |
| 14 | Resource budget settings | Soft CPU and GPU targets per wallpaper or global, quality floor, adaptive quality on or off. Every control is labelled as a soft target with an explanatory note: Windows does not let an ordinary app guarantee GPU limits. | Controls disabled for engines that do not support them. |  |
| 15 | Multi-monitor configuration | Monitor map drawn from real enumeration with friendly names, resolution, DPI and refresh rate. Per-monitor card: wallpaper, mode, profile ceiling, fps limit, pause rules. | Disconnected monitors greyed with remembered settings. | Cards reachable by keyboard. |
| 16 | Scheduler | List of rules: time of day and weekdays, power state, or playlist advance, each mapped to a wallpaper or collection, with priority and conflict display. | No rules: short explainer. | Time pickers are accessible. |
| 17 | Wallpaper Studio | Left asset and template panel, centre live preview (Web engine), right properties (colours, widgets, interaction, power hints, permissions), toolbar Export .nova. | Validation panel lists package problems before export. | Property panel fully keyboard-operable. |
| 18 | General settings | Sections: General, Appearance, Library Storage, Browser, Downloads, Wallpaper Playback, Battery Optimization, GPU Optimization, Multi-monitor, Audio, Startup, Notifications, Privacy, Diagnostics. Reset to defaults per section. |  | Search within settings. |
| 19 | Diagnostics | Detected shell integration strategy and result, codec and hardware-decode table for this PC, GPU adapter chosen, recent errors, log viewer, Export diagnostic bundle (browsing data excluded by default), self-test that applies a test pattern and verifies attach. | Failed checks include the next action. |  |
| 20 | System tray | Icon states: normal, paused, battery saving. Menu: current wallpaper name, Pause or Resume, Profile (Auto, Performance, Balanced, Eco, Ultra Eco, Suspended as a timed override), Next wallpaper when a playlist is active, Open NOVA, Performance, Quit. Quit stops renderers and leaves the poster frame applied. | Tooltip states the active profile and reason. | Native context menu, fully keyboard operable. |

### 17.4 Wireframes

Home:

```
+--------------------------------------------------------------+
| NOVA Live     [ Search wallpapers or sites        ]  AC | Perf |
+------+-------------------------------------------------------+
| Home | Websites                                              |
| Onl. | [Pexels][Pixabay][Wikimedia][Openverse][PolyHaven][ + ]|
| Down.| Recently applied      >                                |
| Lib. | [card][card][card][card]                               |
| Fav. | Recently added        >                                |
|      | [card][card][card][card]                               |
| Perf | Featured samples      >                                |
| Sett.| [card][card][card][card]                               |
+------+-------------------------------------------------------+
```

Downloads:

```
+--------------------------------------------------------------+
| Downloads   [All] [Active] [Completed] [Failed]    Clear done |
+--------------------------------------------------------------+
| [thumb] aurora.mp4   pexels.com   62%  14.2 MB/s  [Pause][x] |
|         =========>.......                                     |
| [thumb] city.glb     polyhaven.com Completed  [Set][Library]  |
| [icon]  scene.zip    example.org   Failed: interrupted [Retry]|
+--------------------------------------------------------------+
```

Performance Center:

```
+--------------------------------------------------------------+
| Performance Center              [ NOVA only | Whole system ] |
+--------------------------------------------------------------+
| CPU 1.2%  | GPU 3D 3%    | GPU Decode 6% | Memory 210 MB     |
| FPS 30    | Frame p95 34 | Battery 62%   | Source: Battery   |
| Profile: Balanced (on battery)   Engine: Video   State: Run  |
| [ sparkline CPU ] [ sparkline GPU ] [ sparkline FPS ]         |
+--------------------------------------------------------------+
```

The numbers in the Performance Center wireframe are layout placeholders only, not measurements.

## 18. Zero-budget deployment strategy

### 18.1 Cost map

| Need | Choice | Cost and limits | Billing risk |
| --- | --- | --- | --- |
| Source hosting and CI | GitHub public repository and GitHub Actions \[D, confirm current free-tier minutes for your repo visibility\] | Free for public repositories | None expected; confirm before adding private repos or paid runners. |
| Distribution and signing | Microsoft Store as MSIX; individual registration is free with no credit card, ID plus selfie verification \[V\]; free signing and hosting for MSIX is stated in Microsoft's announcement coverage \[V\] | Free | None known. Confirm India eligibility (S-12). Store certification review adds time before each release. |
| Direct distribution | Portable ZIP from GitHub Releases | Free \[D, confirm release asset size limits\] | Unsigned binaries trigger SmartScreen warnings and antivirus heuristics \[D\]. Secondary channel only. |
| Optional remote catalogue | Static JSON on GitHub Pages: published site up to 1 GB, soft 100 GB bandwidth per month, soft 10 builds per hour, and not for running a commercial business or SaaS \[V\] | Free | Pages has no overage billing that I verified, but bandwidth over the soft limit can lead to throttling or a request to change approach \[V\]. Keep the catalogue to kilobytes and never host wallpapers there. |
| Wallpaper content | Our own originals (including AI-generated ones you make by hand), plus properly licensed items fetched from the original licensors only where their terms permit | Free | Licence risk, not cost: record provider and licence per item. AI tool terms differ on commercial and redistribution rights; check each tool before bundling its output. |
| Profiling tools | PIX, Windows Performance Recorder and Analyzer, Windows SDK, RenderDoc (optional) \[D\] | Free | None. |
| IDE | Visual Studio Community \[D, confirm the licence conditions apply to your use\] | Free | Licence terms, not cost. |
| Crash and usage telemetry | Local only | Free | None. |

I did not verify other hosts (Cloudflare, Netlify, Firebase, object storage) this session. Before adopting any, record on the project wiki: exact free quota, bandwidth limit, whether a payment card is required, and what happens on overage, with the official pricing link. Until then they are not part of the design.

### 18.2 Optional catalogue

A small `catalogue.json` containing website directory suggestions and sample wallpaper metadata (title, creator, licence, hash, and a direct URL only when the licensor permits hotlinking or direct download). The app fetches it at most daily using conditional requests, sends no identifiers, can be disabled, and works fully without it. To stay safe if the host is ever compromised, the file is signed with a free open-source signature tool (for example an ed25519 key) and the public key is built into the app; unsigned or mismatched catalogues are ignored.

### 18.3 Dependency and licence hygiene

| Dependency | Intended licence | Rule |
| --- | --- | --- |
| Windows App SDK, WebView2 SDK, Windows SDK | Microsoft redistribution terms | Follow redistribution terms for runtimes. |
| Microsoft.Data.Sqlite, CsWin32, a JSON library such as nlohmann/json | MIT \[D\] | Verify at pin time. |
| three.js | MIT \[D\] | Vendored with its licence file. |
| cgltf or tinygltf (if Native 3D is built) | MIT \[D\] | Verify at pin time. |
| libwebp (only if the WIC route fails) | BSD \[D\] | Verify at pin time. |
| FFmpeg, libmpv | LGPL or GPL depending on build | Not used in the baseline. If ever added: LGPL builds only, dynamically linked, with notices. |
| Lively Wallpaper | GPL-3 \[V\] | Behavioural reference only. No code copied. |

A third-party notices file is generated in CI. Decide NOVA's own licence in Phase 0: a permissive or proprietary licence is compatible with this plan only because no GPL code is included. If you later want to reuse Lively code, NOVA would have to be GPL-3.

## 19. Repository structure

One repository, one solution for managed code, one CMake project for native code, shared contracts. Labels: **\[MVP\]** built in Phases 1 to 5, **\[Next\]** Phases 6 to 7, **\[Later\]** Phase 8 and beyond or gated by a spike.

```
nova-live/
  README.md  LICENSE  NOTICE  THIRD-PARTY-NOTICES.md
  global.json  Directory.Build.props  NuGet.config  .editorconfig
  CMakeLists.txt  CMakePresets.json
  contracts/                 [MVP]  JSON Schemas, golden fixtures, small codegen tool
  docs/                      adr/  architecture/  spikes/  benchmark/  runbooks/
  src/
    managed/
      Nova.App/              [MVP]  WinUI 3 shell: Views, ViewModels, Controls, Services, Assets, Strings
      Nova.Agent/            [MVP]  headless host: tray, supervisor, IPC server, message window
      Nova.Core/             [MVP]  settings, result types, logging abstractions, lifecycle
      Nova.Contracts/        [MVP]  generated DTOs, pipe client and server helpers
      Nova.Power/            [MVP]  PowerManager, pure PolicyEngine, hysteresis, shell watcher inputs
      Nova.SystemMonitor/    [MVP basic, Next full]  process and PDH counters
      Nova.Library/          [MVP]  SQLite access, migrations, import, thumbnails, reconciliation
      Nova.Analyzer/         [MVP]  orchestrates the probe process, resource classification
      Nova.Downloads/        [MVP]  DownloadStarting integration, pipeline, policy, finalization
      Nova.Browser/          [MVP]  tabs, website directory, favicon cache, history
      Nova.Packages/         [Next]  .nova validator and installer
      Nova.Studio/           [Later] template-driven Studio
    native/
      nova-renderer/         [MVP]  executable: session loop, pipe client, supervisor handshake
      nova-desktop-bridge/   [MVP]  static library: structural discovery, attach, verify, re-attach
      nova-engine-sdk/       [MVP]  IEngine, RenderBudget, telemetry types
      nova-gfx-common/       [MVP]  D3D11 device, adapter choice, swap chain, pacing, shared HLSL
      nova-engine-video/     [MVP]  Media Foundation backend behind IVideoBackend
      nova-engine-static/    [MVP]  IDesktopWallpaper wrapper and poster frame writer
      nova-engine-gif/       [Next]
      nova-engine-web/       [Next]  WebView2 host, window.nova runtime, audio spectrum
      nova-engine-3d/        [Later] only if spike S-10 justifies it
      nova-probe/            [MVP]  short-lived console process that parses untrusted media
  web-runtime/               [Next]  window.nova shim, rAF wrapper, first-party viewer packages (three.js)
  tests/
    managed/                 unit tests (xUnit), policy table tests, contract tests
    native/                  GoogleTest for bridge logic, pacing, IPC framing
    integration/             VM scripts: Explorer restart, lock, sleep, hot-plug
    ui-smoke/                UI Automation smoke tests
    fixtures/                own sample media, malformed files, hostile archives and manifests
  tools/                     benchmark harness, ETW and PDH scripts, codegen, release scripts
  packaging/                 MSIX manifest and assets, portable ZIP scripts, signing notes
  samples/                   own wallpapers, example .nova packages
  .github/workflows/         build, test, notices, release
```

| Directory | Responsibility and key rule |
| --- | --- |
| contracts | Only place where IPC shapes are defined. Both languages generate from it. |
| Nova.Power | Contains zero UI and zero rendering code; the policy function is pure and table-tested. |
| Nova.Analyzer and nova-probe | Untrusted media is parsed in a short-lived child process, never in the UI process. A parser crash costs one probe, not the app. |
| nova-desktop-bridge | The only code that touches shell window hierarchy. Strategy interface with classic WorkerW and Progman-child implementations. |
| nova-engine-sdk | Engines depend on this and nothing else from NOVA. A new engine is a new directory plus a registration line. |
| web-runtime | JavaScript shipped inside the app, versioned with the runtime API contract. |
| tests/fixtures | Includes hostile inputs: zip bombs, path traversal archives, truncated media, wrong-extension files. |

Avoid excessive abstraction: no dependency-injection framework in native code, no generic plugin loader for engines in v1 (engines are compiled in and chosen by a switch), and no repository-pattern layers on top of SQL beyond one class per aggregate.

## 20. Testing strategy and performance benchmark plan

### 20.1 Test layers

| Layer | Scope | Tooling |
| --- | --- | --- |
| Unit (managed) | Policy engine table tests, hysteresis, download state machine, file name sanitizer, path and archive validators, manifest validator, migrations up from every old version, dedupe | xUnit |
| Unit (native) | Bridge classification given recorded window trees, pacing maths, IPC framing, budget application | GoogleTest |
| Contract | Golden JSON fixtures decoded by C# and C++; version negotiation | Both suites |
| Integration (VM and device) | Attach, Explorer restart, lock, sleep, hot-plug, kill-renderer recovery | Scripted, run on the Windows 11 build matrix |
| UI smoke | Navigation, onboarding, set wallpaper happy path, download list | UI Automation |
| Fuzz and hostile input | Media files, archives, manifests, IPC messages | libFuzzer with sanitizers where the toolchain supports it \[D\], plus fixture corpora |
| Soak | 24 h and 72 h runs for leaks and drift | Benchmark harness |

### 20.2 Test and spike catalogue (IDs used throughout)

| ID | Test |
| --- | --- |
| T-01 to T-04 | Static apply per monitor, fit modes, persistence across reboot, restore original |
| T-05 | Desktop icons visible, selectable and clickable over the animated wallpaper |
| T-06 | Taskbar functional; normal windows draw above the wallpaper; Win+D and Task View behave |
| T-07 | Explorer killed and restarted: wallpaper re-attaches without process restart |
| T-08, T-09 | Lock and unlock; sleep and resume |
| T-10 | Renderer process killed: automatic recovery within the restart budget, then poster fallback |
| T-11, T-12 | Blob and data URL downloads; File System Access API saves (expected not to be captured, fallback works) |
| T-13 | Pause, resume and cancel of a real download |
| T-14 | Network interruption mid-download; retry behaviour |
| T-15 | Duplicate download detected by hash |
| T-16 | Executable disguised as media is rejected or quarantined |
| T-17, T-18 | Archive path traversal; decompression bomb |
| T-19 | Disk full during download and finalization leaves no partial files |
| T-20 to T-26 | Multi-monitor: same, different, span, hot-plug, resolution and DPI change, mixed DPI, lid close and docking, display off |
| T-30 | Policy precedence table (charger never overrides fullscreen or lock) |
| T-31 | Resume latency target |
| T-32 | No profile flapping around thresholds (dead-band and dwell) |
| T-33 | Fullscreen detection: exclusive fullscreen, borderless, video player, presentation mode |
| T-34, T-35 | Energy Saver rule; battery thresholds |
| T-40 | Process mitigation policies do not break rendering |
| T-41 | Pipe ACL: another user and another integrity level cannot connect |
| T-42, T-43 | Malformed media and manifest fuzzing |
| T-50, T-51 | 24 h soak, 72 h memory growth |
| T-52, T-53 | Uninstall and update preserve the library |
| T-54 | Library relocation resumes after interruption |
| T-55, T-56 | Database corruption recovery; migration from old versions |

| Spike | Question it answers |
| --- | --- |
| S-01 | Idle footprint of the Agent as managed versus NativeAOT |
| S-02 | Which attach strategy works on each Windows 11 build, including virtual desktops and Win+D |
| S-03 | Codec and hardware-decode matrix on the Arc 140V: H.264, HEVC, VP9, AV1, WebM |
| S-04 | Apply and first-frame latency |
| S-05 | Media Engine versus Source Reader power and pacing |
| S-06 | Does keyframe stepping save power for 5 fps video |
| S-07 | Effect of efficiency QoS and GPU thread priority |
| S-08 | Web engine rAF wrapper and rasterization scale savings |
| S-09 | WebP decode through WIC on a clean Windows 11 install |
| S-10 | WebGL versus a minimal native renderer power for the same 3D scene |
| S-11 | Download retry after restart and signed-URL behaviour |
| S-12 | Store registration and MSIX submission from India |
| S-13 | Which battery power measurement method works on this laptop (battery discharge rate via WMI, Energy Meter counters, battery report) |
| S-14 | Are per-process GPU engine counters for 3D and Video Decode exposed on the Arc 140V, so Performance Center can show them |

### 20.3 Benchmark protocol against Lively

No benchmark numbers are claimed anywhere in this document. The plan below produces them.

**Controls.** Same Windows build, same power mode, fixed display brightness, same wallpaper file, resolution, codec and frame rate, same monitor configuration, background apps closed, Windows Update and indexing paused, Lively version pinned and recorded, both apps configured with equivalent pause rules. Each configuration: 10 minute warm-up, then at least 5 runs of 30 minutes, on AC and on battery. Always include two baselines: no wallpaper process, and a static wallpaper.

| Metric | Measurement method |
| --- | --- |
| CPU | PDH process counters summed over the app and all its child processes (Lively's helper players and browsers, WebView2 children for NOVA), average and peak; cross-check with a WPR CPU trace |
| GPU 3D and Video Decode | PDH GPU Engine counters filtered by process id and engine type (depends on S-14); cross-check with Task Manager and a PIX capture |
| RAM | Working set and private bytes summed over all child processes |
| FPS and frame time | PresentMon or ETW present events, reporting p50, p95 and p99 frame time and missed presents |
| Battery | Controlled discharge from a fixed start level for a fixed duration, repeated; use the method that S-13 proves usable; report percentage drop and discharge-rate samples |
| Startup | Time from apply command to first presented frame, from ETW markers |
| Resume | Time from unlock, fullscreen exit or wake to first presented frame |
| Stability | 24 h and 72 h soak: crashes, handle count, working set slope |

**Reporting rules.** Report median and range per metric. Discard runs disturbed by background activity and say so. A claim of being better than Lively is allowed only when the median difference exceeds the run-to-run variance in the same configuration. Results are specific to this machine and are not extrapolated to other hardware. Free tools: PIX, Windows Performance Recorder and Analyzer, PresentMon, typeperf and PDH, powercfg battery and energy reports \[D\].

## 21. Phased development roadmap

Sizes are relative effort (S, M, L), not calendar estimates, because I cannot honestly predict your pace. Each phase is independently testable and ends with a working build. Do not start a phase before the previous one meets its definition of done.

### Phase 0: Research and technical validation (M)

| Field | Detail |
| --- | --- |
| Features | Run spikes S-01 to S-14. Set up Visual Studio with Windows App SDK, .NET 10 and C++ desktop workloads, CMake, a Windows 11 VM matrix, GitHub repository and CI skeleton. Check that the NOVA name is available for Store reservation. Choose NOVA's licence. |
| Dependencies | None. |
| Deliverables | A written result per spike under docs/spikes, updated ADRs, a go or no-go note on the attach strategy, the codec matrix for the Arc 140V, the measurement method for power and GPU engines. |
| Tests | Prototype versions of T-05 to T-07 using a throwaway window. |
| Acceptance | A test window attaches behind the icons on the dev machine and at least one other Windows 11 build with icons clickable; codec matrix complete; S-13 and S-14 each say which metrics are measurable. |
| Risks | Attach fails on a build: the fallback design is then the product for that build. |
| Done when | Every spike has a recorded result and you have approved the ADR changes it caused. |

### Phase 1: Application foundation (M)

| Field | Detail |
| --- | --- |
| Features | WinUI 3 shell with NavigationView and empty states for all pages, themes, Mica; Agent skeleton with tray and single instance; settings store; SQLite with migrations; structured logging; contract codegen; App to Agent hello over the pipe; MSIX packaging skeleton and portable build; CI build and tests. |
| Dependencies | Phase 0 decisions. |
| Deliverables | Nova.App, Nova.Agent, Nova.Core, Nova.Contracts, contracts/, packaging/, CI workflow. |
| Tests | Migration tests, contract tests, theme switching, tray lifecycle, single-instance, T-41. |
| Acceptance | App launches and navigates every page; closing the App leaves only the Agent resident; Agent idle footprint is recorded as the baseline (S-01 decision applied). |
| Risks | Windows App SDK 2.x API changes; packaged versus unpackaged behaviour differences. |
| Done when | CI green, MSIX installs and uninstalls cleanly, baseline recorded. |

### Phase 2: Basic wallpaper engine (L, hardest phase)

| Field | Detail |
| --- | --- |
| Features | Static wallpapers through IDesktopWallpaper with poster-frame invariant; nova-renderer with the desktop bridge; Media Foundation video engine for H.264 MP4; pause and resume; supervisor and crash recovery; Explorer restart handling; lock and unlock; per-monitor same or different wallpapers. |
| Dependencies | Phase 1 IPC; Phase 0 spikes S-02, S-03, S-05. |
| Deliverables | nova-renderer, nova-desktop-bridge, nova-engine-sdk, nova-gfx-common, nova-engine-video, nova-engine-static, supervisor in Agent. |
| Tests | T-01 to T-10, T-20 to T-24. |
| Acceptance | AC-01 to AC-06 in section 23. |
| Risks | R-01, R-02, R-03. |
| Done when | All listed tests pass on the dev machine and on the VM matrix, and a 24 hour soak shows no crash. |

### Phase 3: Adaptive power engine (M)

| Field | Detail |
| --- | --- |
| Features | Power inputs, PolicyEngine with precedence and hysteresis, fullscreen detection, display and session suspension, Eco profiles, efficiency QoS, minimum-power adapter selection, basic Performance Center showing only metrics S-13 and S-14 proved measurable. |
| Dependencies | Phase 2. |
| Deliverables | Nova.Power, Nova.SystemMonitor (basic), budget handling in the renderer, Performance Center v1. |
| Tests | T-30 to T-35, T-31. |
| Acceptance | Policy table tests pass; real battery transitions on the dev machine switch profiles as specified without flapping; Suspended state shows no frame callbacks. |
| Risks | Fullscreen detection edge cases, per-monitor display off not distinguishable. |
| Done when | Measured paused-state overhead is recorded against the no-wallpaper baseline. |

### Phase 4: Local library (L)

| Field | Detail |
| --- | --- |
| Features | First-launch library setup, import by picker and drag-and-drop, probe process and Analyzer, thumbnails, database, SHA-256 dedupe, missing-file repair, details page, favorites, Set as Wallpaper for local items, Optimize v1 (variant transcode for video), library relocation and metadata export. |
| Dependencies | Phase 2 and 3. |
| Deliverables | Nova.Library, Nova.Analyzer, nova-probe, Library, Details and Preview screens. |
| Tests | T-15, T-52 to T-56, partial T-42. |
| Acceptance | Importing a large folder never blocks the UI; duplicates are detected; a moved file is re-linked by hash; the library survives uninstall. |
| Risks | Thumbnail memory growth; probe edge cases. |
| Done when | Fuzz corpus for probe runs clean and a 500-file import test passes. |

### Phase 5: Online browser and downloads (L)

| Field | Detail |
| --- | --- |
| Features | WebView2 browser with tabs, website directory with add, edit and remove, download pipeline with policy, progress, pause, resume, cancel and retry, verification, quarantine, atomic finalization, unread badge, toast, import and watched-folder fallbacks, source metadata capture. |
| Dependencies | Phase 4 (library finalization). |
| Deliverables | Nova.Browser, Nova.Downloads, Online, Browser and Downloads screens. |
| Tests | T-11 to T-19. |
| Acceptance | Hand-run downloads from the default tile sites complete, land in the library with source recorded, and increment the badge; an executable is rejected; fallbacks documented in the UI. |
| Risks | Embedded browser refused by some sites; website behaviour changes. |
| Done when | T-11 and T-12 outcomes are recorded honestly and reflected in the UI help text. |

### Phase 6: Additional wallpaper engines (L)

| Field | Detail |
| --- | --- |
| Features | GIF engine; Web engine with window.nova, rAF wrapper, rasterization scale, audio spectrum bridge; package validator and installer; GLB viewer package through three.js; parallax and depth-map package; native 3D only if S-10 says yes. |
| Dependencies | Phase 2 to 5. |
| Deliverables | nova-engine-gif, nova-engine-web, web-runtime, Nova.Packages, sample packages. |
| Tests | T-43, hostile package fixtures, web throttling measurements from S-08. |
| Acceptance | Each format in the routing table either plays or fails with a precise message; hostile packages are rejected; web wallpapers cannot reach the network or files by default. |
| Risks | WebView2 memory and process overhead; packages that ignore throttling. |
| Done when | Resource class for each sample is measured, not provisional. |

### Phase 7: Advanced optimization (M)

| Field | Detail |
| --- | --- |
| Features | Quality controller and knob ladders, soft budgets, per-wallpaper learned ceilings, resource analytics, full Performance Center, audio manager. |
| Dependencies | Phase 3 and 6. |
| Deliverables | Controller in the renderer SDK, budgets UI, analytics store. |
| Tests | Controller simulation tests with synthetic load, T-32 extended, soak T-50. |
| Acceptance | Under induced load the controller degrades then recovers without oscillation; budgets are labelled soft everywhere. |
| Risks | Oscillation; misleading metrics. |
| Done when | Measured benefit is documented per engine. |

### Phase 8: Advanced functionality (L)

| Field | Detail |
| --- | --- |
| Features | Playlists, scheduler, time-of-day dynamic wallpapers, Wallpaper Studio with templates and .nova export, span mode and multi-monitor polish. |
| Dependencies | Phase 6 and 7. |
| Deliverables | Scheduler, Nova.Studio, playlist support in engines. |
| Tests | Scheduler rule conflict tests, export and re-import round trip, T-22. |
| Acceptance | Exported packages pass the same validator as imported ones. |
| Risks | Scope creep toward a general editor. |
| Done when | Studio is limited to the vetted templates in section 15. |

### Phase 9: Production release (M)

| Field | Detail |
| --- | --- |
| Features | Store submission, startup task, update strategy, security review against section 16, compatibility matrix, benchmark report against Lively, documentation, third-party notices. |
| Dependencies | All. |
| Deliverables | Signed MSIX, portable ZIP, docs site, benchmark report. |
| Tests | T-50 to T-53, full matrix, section 20.3 protocol. |
| Acceptance | Release checklist signed off; benchmark claims limited to what the data supports. |
| Risks | Store certification delays. |
| Done when | A clean-machine install, update and uninstall passes. |

## 22. Risk register

| ID | Risk | Likelihood | Impact | Mitigation |
| --- | --- | --- | --- | --- |
| R-01 | Animated embedding breaks on a Windows build \[U\] | Medium | Critical | Two strategies, structural discovery, VM matrix, kill switch to poster fallback, S-02 first |
| R-02 | Hardware decode unavailable or codec missing on user PCs | Medium | High | Capability probe, precise messages, Optimize to H.264, software fallback with caps |
| R-03 | Renderer leaks or crashes under long runs | Medium | High | Supervisor, soak tests, memory budget, device-lost handling |
| R-04 | WebView2 downloads not captured for some sites | High | Medium | Documented limits, manual import, watched folder, external browser path |
| R-05 | Embedded browser blocked by some sites | Medium | Medium | Open externally button, honest messaging |
| R-06 | Windows App SDK servicing window is short (2.x listed to 04/29/2027 \[V\]) | High | Medium | Yearly upgrade budget, pin versions, CI against next version |
| R-07 | GPL contamination from reusing Lively code | Low if disciplined | High | Clean-room rule, review checklist, ADR-9 |
| R-08 | Antivirus false positives | Medium | Medium | No hooks or injection, Store signing, minimal privileges |
| R-09 | Power savings smaller than hoped | Medium | High | Measure first (S-05, S-07, S-08), report honestly, tune by data |
| R-10 | Web wallpapers cost too much memory and power | High | Medium | Classify honestly, throttling, steer users to video for efficiency |
| R-11 | Licensing or AI-output redistribution problems for bundled samples | Medium | Medium | Provenance recorded per item, bundle only what you can redistribute |
| R-12 | Store registration or certification issue (India eligibility, review time) | Low to Medium | Medium | S-12 early, portable ZIP as secondary |
| R-13 | Scope creep from 32 deliverables and 9 phases | High | High | Phase gates, MVP definition in section 23, Native 3D deferred |
| R-14 | Lively or other apps changing user's wallpaper concurrently | Low | Low | Detect foreign wallpaper changes, ask before overriding |
| R-15 | Library corruption through interrupted moves | Low | High | Journal, hash verification, delete only after confirmation |
| R-16 | Metrics misreported (GPU counters absent or wrong) | Medium | Medium | Show Unavailable, never fabricate, validate against Task Manager and PIX |
| R-17 | Name collision for NOVA Live in the Store or trademark space | Medium | Medium | Check in Phase 0 and keep the name configurable in packaging |

## 23. MVP, order of implementation and traceability

### 23.1 MVP definition

MVP is the end of Phase 5: reliable static and H.264 video wallpapers, the adaptive power engine, the local library, the browser and the download manager with one-action Set as Wallpaper. GIF, Web, 3D, Studio, scheduler and the quality controller are post-MVP.

### 23.2 First MVP acceptance criteria

| ID | Criterion |
| --- | --- |
| AC-01 | Static JPG, PNG, BMP and WebP (where supported) apply per monitor with no NOVA renderer running. |
| AC-02 | An H.264 MP4 plays behind desktop icons; icons stay clickable; the taskbar and normal windows are unaffected (T-05, T-06). |
| AC-03 | Killing the renderer recovers automatically; killing Explorer re-attaches without a process restart (T-07, T-10). |
| AC-04 | Lock, unlock, sleep and resume behave as specified (T-08, T-09). |
| AC-05 | Two monitors with different wallpapers work, and hot-plug touches only the affected monitor (T-20 to T-24). |
| AC-06 | Closing the App leaves the wallpaper playing with only the Agent resident. |
| AC-07 | Power policy passes the precedence table; a connected charger never overrides fullscreen or lock pause (T-30, T-32). |
| AC-08 | Fullscreen game or video pauses and resumes within the latency targets (T-31, T-33). |
| AC-09 | Performance Center shows only measurable metrics, with Unavailable otherwise. |
| AC-10 | Import of a large folder keeps the UI responsive; duplicates are detected by hash. |
| AC-11 | Library files survive uninstall and update; a relocated library re-links (T-52 to T-54). |
| AC-12 | A browser download from a default tile site is captured, verified, finalized, shows the badge and a toast, and offers Set as Wallpaper. |
| AC-13 | A disguised executable, a traversal archive and a decompression bomb are all rejected (T-16 to T-18). |
| AC-14 | Uncapturable downloads have a working manual import or watched-folder path. |
| AC-15 | Unsupported formats and codecs produce precise, actionable errors. |
| AC-16 | No administrator rights, service or hook is used anywhere. |

### 23.3 Recommended implementation order

1. Phase 0 spikes, attach strategy first (S-02), then measurement methods (S-13, S-14), then codec matrix (S-03).
2. Contracts and IPC before any feature, so C# and C++ never drift.
3. PolicyEngine as a pure, table-tested function early; it is cheap and removes risk.
4. Static wallpaper path, then the renderer shell with a trivial coloured-quad engine to prove attach, recovery and shell events before adding video.
5. Video engine with the simpler Media Engine design, then S-05 comparison.
6. Probe process before the library UI, so untrusted parsing is isolated from day one.
7. Library before browser, because downloads finalize into the library.
8. Browser and downloads last in the MVP, with the capture limits documented in the UI.

### 23.4 Traceability matrix

| Feature | Responsible modules | Acceptance and tests |
| --- | --- | --- |
| Static wallpaper | nova-engine-static, Nova.Agent | AC-01, T-01 to T-04 |
| Video wallpaper | nova-engine-video, nova-renderer, nova-gfx-common | AC-02, T-05, T-06 |
| Desktop hosting and recovery | nova-desktop-bridge, Agent supervisor | AC-03, AC-04, T-07 to T-10 |
| Multi-monitor | Agent, bridge, renderer | AC-05, T-20 to T-26 |
| Power profiles and policy | Nova.Power | AC-07, T-30 to T-35 |
| Fullscreen and gaming mode | Nova.Power | AC-08, T-33 |
| Performance Center | Nova.SystemMonitor, renderer telemetry | AC-09, S-13, S-14 |
| Library, import, dedupe | Nova.Library | AC-10, T-15, T-54 |
| Analyzer | Nova.Analyzer, nova-probe | AC-15, T-42 |
| Set as Wallpaper | App, Agent, Library | AC-01, AC-02, AC-15 |
| Browser | Nova.Browser | AC-12, T-11 |
| Website directory | Nova.Browser, Library | AC-12 |
| Download manager | Nova.Downloads | AC-12 to AC-14, T-11 to T-19 |
| Storage and backup | Nova.Library | AC-11, T-52 to T-56 |
| Crash recovery | Agent supervisor, renderer | AC-03, T-10 |
| GIF | nova-engine-gif | Phase 6 tests |
| Web wallpapers | nova-engine-web, web-runtime, Nova.Packages | T-43, S-08 |
| GLB and parallax | web-runtime viewer packages | Phase 6 tests, S-10 |
| Adaptive quality | renderer SDK controller | Phase 7 tests |
| Scheduler and playlists | Agent, Library | Phase 8 tests |
| Studio and .nova export | Nova.Studio, Nova.Packages | Phase 8 round trip |
| Installer and updates | packaging | T-52, T-53 |
| Security controls | cross-cutting | T-16 to T-18, T-40 to T-43 |

## 24. Assumptions, open questions and what I need from you

Nothing below blocks the blueprint. Each item has a default, so approval can be one reply.

| # | Question | My default if you do not decide |
| --- | --- | --- |
| 1 | NOVA's own licence: permissive or proprietary, or GPL-3 if you want to reuse Lively code | Permissive or proprietary, with zero Lively code (ADR-9) |
| 2 | Distribution: Store MSIX first, portable ZIP second | As written (ADR-8), pending S-12 |
| 3 | Defer the native Direct3D 3D engine and ship GLB through the Web engine first | Defer, decide by S-10 |
| 4 | Ultra Eco on video without a pre-made low-fps variant becomes paused with poster | As written |
| 5 | Windows 11 only; no Windows 10 or ARM64 in v1 | As written |
| 6 | Download size caps: prompt above 1 GB, hard cap 4 GB | As proposed, user-configurable |
| 7 | Browsing history stored locally, on by default, clearable | On, with a clear toggle in Privacy settings |
| 8 | Watched Downloads folder import is opt-in; default action is move | As written |
| 9 | Bundled sample wallpapers are your own originals only | As written |
| 10 | Whether to publish the project as open source (this also enables free open-source code-signing options that I did not verify) | Not assumed |

Known unknowns carried into Phase 0: the exact attach behaviour on each Windows 11 build, codec and hardware decode coverage on your GPU, whether per-process GPU engine counters are exposed, which battery measurement method works on your laptop, and how much power the Web engine costs in practice. Each has a spike, and the plan changes only if a spike says it must.

After you approve or amend this blueprint, the next deliverable is a Phase 0 work order: one page per spike with exact steps, expected outputs and pass or fail rules, suitable for a coding agent.
