<div align="center">
  <img src="src/managed/Nova.App/Assets/MasterIcon1024.png" alt="NOVA Live Wallpapers app icon" width="148" />
  <h1>NOVA Live — The Adaptive Live Wallpaper Engine for Windows</h1>
  <p><strong>Turn your desktop into a living canvas. Keep performance in balance.</strong></p>
  <p>
    A native Windows wallpaper experience bringing together video, GIF and web wallpapers, a personal library, online discovery, scheduling and power-aware playback.
  </p>
  <p>
    <a href="https://apps.microsoft.com/detail/9N28WM0P3SZ6?hl=en-us&gl=IN"><strong>⬇ Get NOVA on Microsoft Store</strong></a>
    &nbsp;·&nbsp;
    <a href="https://github.com/loki-teche99/Nova-Live-Wallpaper/issues">Report a bug</a>
    &nbsp;·&nbsp;
    <a href="https://github.com/loki-teche99">MadeByLokesh</a>
  </p>
  <p>
    <img src="https://img.shields.io/badge/platform-Windows%2011%20x64-0078D4?logo=windows11&logoColor=white" alt="Platform: Windows 11 x64" />
    <img src="https://img.shields.io/badge/UI-WinUI%203-5C2D91" alt="UI: WinUI 3" />
    <img src="https://img.shields.io/badge/managed-.NET%2010-512BD4?logo=dotnet&logoColor=white" alt="Managed stack: .NET 10" />
    <img src="https://img.shields.io/badge/native-C%2B%2B20-00599C?logo=cplusplus&logoColor=white" alt="Native stack: C++20" />
    <img src="https://img.shields.io/badge/available-Microsoft%20Store-00A4EF?logo=microsoftstore&logoColor=white" alt="Available on Microsoft Store" />
  </p>
</div>
---

## 🌌 Overview

**NOVA Live Wallpapers** is a Windows desktop personalization application developed by **MadeByLokesh**. It is built to do more than replace a static desktop background: NOVA brings together a wallpaper library, multiple rendering engines, an online browsing and download workflow, power-aware playback controls, playlists, scheduling and a wallpaper-studio workflow in one native Windows experience.

NOVA is designed around a simple idea: **your desktop should look great without wasting your laptop's resources when it does not need to.** Its architecture separates the app interface from the background agent and native renderer. That lets the user close the main window while wallpaper sessions can continue under the agent's supervision. A power-policy and adaptive-quality system can adjust or pause rendering based on system conditions.

NOVA is available on the Microsoft Store:

<p align="center">
  <a href="https://apps.microsoft.com/detail/9N28WM0P3SZ6?hl=en-us&gl=IN">
    <img src="https://img.shields.io/badge/Download-NOVA%20Live%20Wallpapers-0078D4?style=for-the-badge&logo=microsoftstore&logoColor=white" alt="Download NOVA Live Wallpapers from Microsoft Store" />
  </a>
</p>

> **Project status:** The Microsoft Store edition is published. This repository contains the application source, native rendering components, tests, samples and engineering documentation. Some Windows-shell and hardware-dependent scenarios still need validation across additional Windows builds, graphics drivers and multi-monitor configurations. See [Development Status](docs/DEVELOPMENT_STATUS.md) and the [Requirement Compliance Matrix](docs/REQUIREMENT_COMPLIANCE_MATRIX.md) for the detailed status rather than treating every listed capability as universally verified on every PC.

## ✨ What NOVA Brings to Your Desktop

### 🎬 Wallpaper Experiences

- **Static wallpapers** — apply image wallpapers using Windows' desktop-wallpaper interface.
- **Video wallpapers** — play supported video files through the native video pipeline. H.264 MP4 is the baseline format; other codecs depend on Windows codec availability and compatible hardware.
- **Animated GIF wallpapers** — decode and display multi-frame GIFs with a native rendering path.
- **Web wallpapers** — host local or packaged web-based wallpaper experiences through WebView2.
- **3D and interactive scenes** — the project includes web-runtime templates for 3D model viewing and interactive visual experiences.
- **Parallax and audio-reactive concepts** — runtime templates provide a foundation for depth-based and audio-reactive wallpaper experiences.

### 🗂️ Your Personal Wallpaper Library

- Import wallpapers into a local library.
- Analyse file signatures and media metadata instead of trusting file extensions alone.
- Detect duplicate imports with SHA-256 hashing.
- Track missing files and support library repair or relocation workflows.
- Browse curated sample wallpapers included with the project.

### 🌐 Discover, Download and Apply

- Built-in online browsing experience powered by WebView2.
- Download capture and download-management workflow.
- Track downloads and manage their progress from the Downloads area.
- Move from a completed local download into the wallpaper workflow.

### ⚡ Playback, Power and Performance

- Power profiles: **Performance, Balanced, Eco, Ultra Eco and Suspended**.
- Power-policy evaluation based on system state, including battery/AC conditions.
- Fullscreen-aware pause policy so wallpaper playback can yield resources to foreground content.
- Adaptive quality controls with hysteresis and learned limits.
- A Performance Center that is intended to show measured values honestly; unavailable metrics should be shown as unavailable rather than fabricated.
- Renderer supervision and recovery paths for failed wallpaper sessions.

### 🎨 Make Your Desktop Your Own

- Wallpaper playlists and collections.
- Sequential and shuffle playback options.
- Time-of-day scheduling and dynamic transitions.
- Wallpaper Studio workflow with `.nova` package export/import support.

> **Compatibility note:** Wallpaper format support, hardware decoding, frame pacing and animated desktop attachment can vary with Windows version, codec extensions, graphics drivers and display configuration. H.264 MP4 is the documented baseline for video. The project targets Windows 11 x64; Windows 10 and Windows on ARM are not current v1 targets.

## 🧩 System Architecture

NOVA is split into three main runtime parts:

1. **NOVA.App** — the WinUI 3 desktop interface. It hosts the main navigation, wallpaper library, online browser, downloads, studio, performance and settings experiences.
2. **NOVA.Agent** — a background process responsible for tray/lifecycle behavior, power policy, IPC and renderer supervision.
3. **`nova-renderer.exe`** — a native C++ renderer process that hosts the wallpaper engine selected for an active session.

The managed components communicate through versioned, length-prefixed JSON messages over Windows named pipes. Local library metadata is stored in SQLite. Native rendering uses Direct3D 11 and Windows media/graphics APIs.

```mermaid
flowchart LR
    U[User] --> APP[NOVA.App<br/>WinUI 3 / C#]
    APP <--> DB[(SQLite library)]
    APP <-->|Named-pipe IPC| AGENT[NOVA.Agent<br/>Power policy and supervision]
    AGENT -->|Start / control session| R[nova-renderer.exe<br/>C++20]
    R --> BRIDGE[DesktopBridge]
    R --> ENGINE[Static / Video / GIF / Web engines]
    ENGINE --> GPU[Direct3D 11 / Windows media APIs]
    GPU --> DESKTOP[Windows desktop]
```

### 🛠️ Technology Stack

| Area | Technology | Role |
|---|---|---|
| Desktop UI | C#, .NET 10, WinUI 3, Windows App SDK | Native Windows application and navigation |
| Background lifecycle | C#, .NET 10 | Agent, tray/lifecycle work and renderer supervision |
| Native renderer | C++20, MSVC, CMake | Wallpaper rendering and desktop integration |
| Graphics | Direct3D 11, DXGI, HLSL | GPU rendering, swap chains and frame pacing |
| Video | Media Foundation | Video decoding and playback pipeline |
| Images and GIF | Windows Imaging Component (WIC) | Image decoding and animated GIF frames |
| Web content | WebView2 | Online browsing and web-based wallpaper runtime |
| Desktop integration | Win32 and `IDesktopWallpaper` | Static wallpaper application and animated desktop attachment |
| App-to-agent communication | Windows named pipes, JSON | Versioned local IPC |
| Local metadata | SQLite via `Microsoft.Data.Sqlite` | Wallpaper, download, playlist and application data |
| Managed tests | xUnit | Automated managed-code tests |
| Native build | CMake and MSVC | Native libraries, renderer and native test executable |
| Packaging | MSIX / WinApp CLI | Windows application packaging |

## 📁 Repository Structure

```text
Nova-Live-Wallpaper/
├── NovaLive.slnx
├── src/
│   ├── managed/
│   │   ├── Nova.App/              # WinUI 3 application
│   │   ├── Nova.Agent/            # Background agent and supervisor
│   │   ├── Nova.Contracts/        # IPC contracts and DTOs
│   │   ├── Nova.Core/             # Core models and domain logic
│   │   ├── Nova.Library/          # SQLite library and file services
│   │   └── Nova.Power/            # Power policy and adaptive quality
│   └── native/
│       ├── nova-desktop-bridge/   # Windows desktop-window integration
│       ├── nova-engine-sdk/       # Native engine interfaces
│       ├── nova-engine-static/    # Static image engine
│       ├── nova-engine-video/     # Video engine
│       ├── nova-engine-gif/       # Animated GIF engine
│       ├── nova-engine-web/       # WebView2 wallpaper engine
│       ├── nova-gfx-common/       # Shared D3D11 and graphics utilities
│       ├── nova-renderer/         # Native renderer executable
│       └── CMakeLists.txt
├── packages/
│   └── web-runtime/               # Web wallpaper runtime templates
├── samples/                       # Sample wallpaper content
├── tests/
│   ├── managed/                   # Managed xUnit tests
│   └── native/                    # Native test harness
├── docs/                          # Architecture, build, audit and validation docs
├── tools/                         # Development, diagnostics and packaging scripts
└── README.md
```

## 🚀 Get NOVA

### Install from Microsoft Store

The easiest way to use NOVA is through its Microsoft Store listing:

**[Install NOVA Live Wallpapers](https://apps.microsoft.com/detail/9N28WM0P3SZ6?hl=en-us&gl=IN)**

### Supported System Target

- **Operating system:** Windows 11, 64-bit.
- **Minimum Windows platform version declared by the app project:** `10.0.22621.0`.
- **Architecture:** x64.
- **Video playback:** codec and hardware-decoding support depends on the Windows installation, media extensions, GPU and driver.

The Store package is the recommended route for normal users. Building from source is intended for developers and contributors.

## 👩‍💻 Build NOVA from Source

The commands below reflect the repository's documented build workflow. Tool versions and setup notes are maintained in [`docs/BUILD.md`](docs/BUILD.md).

### Prerequisites

The documented development baseline includes:

- Windows 11 x64.
- .NET 10 SDK.
- Visual Studio C++ build tools / MSVC and a compatible Windows SDK.
- CMake 3.25 or later (the documented environment used CMake 4.4.4).
- Windows App SDK 2.7.0 and WinApp CLI 0.8.0 for the documented build baseline.
- WebView2 runtime and the WebView2 native SDK package for the native Web engine.

### 1. Clone the repository

```powershell
git clone https://github.com/loki-teche99/Nova-Live-Wallpaper.git
cd Nova-Live-Wallpaper
```

### 2. Restore and build the managed solution

```powershell
dotnet restore NovaLive.slnx
dotnet build NovaLive.slnx -c Debug
```

### 3. Run managed tests

```powershell
dotnet test NovaLive.slnx -c Debug --logger "console;verbosity=detailed"
```

### 4. Build the native renderer and native tests

```powershell
cmake -S src/native -B build/native -A x64
cmake --build build/native --config Release
```

Run the native test executable:

```powershell
.\build\native\Release\nova-native-tests.exe
```

**WebView2 SDK path note:** the current native CMake configuration defines `WEBVIEW2_ROOT` in `src/native/CMakeLists.txt`. Before building on another computer, check that this path points to the local WebView2 native SDK package and update it if necessary. The current value is a development-machine path, not a portable repository-relative path.

### 5. Run the Windows app

With the required native renderer output available, run:

```powershell
winapp run src/managed/Nova.App --detach
```

### 6. Create an unsigned MSIX package

```powershell
winapp package src/managed/Nova.App/Nova.App.csproj -c Release --no-sign
```

This command creates a local package for development/testing or Store-submission preparation. A no-sign package is not the same as an installed, Store-certified release. Follow the Microsoft Store Partner Center submission and signing workflow for distribution.

## 🧪 Testing and Engineering Verification

The repository contains two test layers:

- **Managed tests** — domain logic, power-policy decisions, library/storage behavior, file analysis, download management, package validation, scheduling and IPC-related behavior.
- **Native tests** — graphics-adapter selection, desktop-window-tree classification, frame pacing, video decode, renderer IPC, GIF playback and Web engine lifecycle behavior.

The repository also includes validation notes and diagnostic scripts for areas that are difficult to test in a unit-test process, such as desktop attachment, DPI/monitor behavior, suspend/resume and renderer recovery.

Useful engineering references:

- [Build and Packaging Guide](docs/BUILD.md)
- [Development Status and Roadmap](docs/DEVELOPMENT_STATUS.md)
- [Requirement Compliance Matrix](docs/REQUIREMENT_COMPLIANCE_MATRIX.md)
- [Final Engineering Audit](docs/FINAL_ENGINEERING_AUDIT.md)
- [Architecture Decision Records](docs/ARCHITECTURE_DECISIONS.md)
- [Complete Regression Matrix](docs/COMPLETE_REGRESSION_MATRIX.md)
- [Agent and Renderer Lifecycle](docs/AGENT_RENDERER_LIFECYCLE.md)
- [D3D11 Rendering Validation](docs/D3D11_RENDERING_VALIDATION.md)
- [DesktopBridge DPI and Monitor Validation](docs/DESKTOPBRIDGE_DPI_AND_MONITOR_VALIDATION.md)
- [Crash and Recovery Validation](docs/CRASH_AND_RECOVERY_VALIDATION.md)
- [Database and Storage Integrity](docs/DATABASE_AND_STORAGE_INTEGRITY.md)
- [Download-to-Wallpaper Validation](docs/DOWNLOAD_TO_WALLPAPER_VALIDATION.md)

Test and audit results in documentation are point-in-time records. Re-run the relevant commands on the current commit and target hardware before using them as release evidence.

## 💡 Engineering Principles

- **Native Windows experience:** use WinUI 3 for the application and native Windows APIs for system integration.
- **Separate UI and playback lifetimes:** closing the main window should not automatically terminate a wallpaper session.
- **Power-aware rendering:** use explicit render budgets and suspend playback when conditions call for it.
- **Local-first data:** keep wallpaper files and library metadata under the user's control; the architecture does not require a NOVA cloud backend or account for core operation.
- **Measured performance:** report measured metrics and label unavailable metrics honestly.
- **Recoverable desktop integration:** isolate shell-dependent animated attachment behind DesktopBridge and provide a static-wallpaper fallback.
- **Small, testable components:** keep managed domain logic, IPC contracts and native rendering engines separated.

## ⚠️ Known Constraints

- The current target is **Windows 11 x64**. Windows 10 and ARM64 are not supported targets for this version of the project.
- Animated wallpaper placement relies on Windows desktop-shell window behavior. Windows updates may change that behavior, so attachment must be validated on the target Windows build.
- Some codec formats require Windows media extensions or suitable hardware/driver support. H.264 MP4 is the documented baseline.
- Multi-monitor, mixed-DPI, Explorer-restart, lock/unlock and sleep/resume scenarios require hardware- and OS-specific validation; consult the compliance matrix for the latest recorded status.
- Web wallpaper behavior is subject to WebView2 capabilities and the APIs exposed by the local wallpaper runtime.

## 🤝 Contributing

Contributions, bug reports and carefully documented reproduction steps are welcome.

1. Check the existing [issues](https://github.com/loki-teche99/Nova-Live-Wallpaper/issues) before opening a duplicate.
2. For a bug report, include the Windows build, app version, GPU and driver version, wallpaper format, monitor setup, relevant NOVA logs and clear reproduction steps. Remove personal information from logs before sharing them.
3. For a feature proposal, explain the user problem, expected behavior, performance or power impact, and how the change can be tested.
4. Keep changes focused. Add or update managed/native tests and the relevant documentation when behavior changes.
5. Do not commit generated build output, local databases, signing certificates, private keys, credentials, personal backups or large duplicate archives.
6. Do not add wallpaper media unless you have permission to redistribute it. Include the source and license for any third-party assets.

For substantial changes, open an issue first so the design can be discussed before implementation.

## 🔒 Privacy and Data Handling

NOVA's documented architecture is local-first: the wallpaper library and its metadata are stored on the device, and core wallpaper playback does not depend on a NOVA-hosted cloud service or a user account. The project also documents local handling for browsing and download records. Review the app's current Store privacy disclosures and the implementation before making a privacy or data-retention decision; this README is not a substitute for the Store privacy statement.

## 📜 License

**No `LICENSE` file is currently present in this repository.** Until the project owner adds an explicit license, the source code remains under its default copyright protection. Public visibility on GitHub does not grant permission to copy, modify, redistribute or commercially use the code. If you intend to accept external contributions or publish NOVA as an open-source project, add a license and contribution terms before inviting reuse.

## 🙌 Acknowledgements

NOVA is built on the Windows platform and uses technologies including WinUI 3, Windows App SDK, .NET, WebView2, Direct3D 11, Media Foundation, Windows Imaging Component, SQLite and CMake. Their respective owners and maintainers deserve credit for the tools and platform capabilities that make this project possible.

---

<div align="center">
  <strong>NOVA Live Wallpapers</strong><br />
  Crafted by <a href="https://github.com/loki-teche99">MadeByLokesh</a><br />
  <a href="https://apps.microsoft.com/detail/9N28WM0P3SZ6?hl=en-us&gl=IN">Install from Microsoft Store</a>
</div>
