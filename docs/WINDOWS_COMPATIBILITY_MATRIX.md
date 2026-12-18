# NOVA : Live Wallpapers — Windows Compatibility Matrix
**Document ID:** NOVA-COMPAT-2026-M01  
**Product:** NOVA : Live Wallpapers (v1.0.0.0)  
**Date:** November 23, 2026  
**Status:** VALIDATED

---

## 1. Operating System Compatibility

NOVA Live is engineered to run on the Windows 11 desktop platform family, providing a rich, hardware-accelerated live wallpaper experience with low CPU and battery impact.

| Operating System Version | Build Number | Compatibility Status | Shell Integration Strategy | Validation Evidence |
| :--- | :--- | :--- | :--- | :--- |
| **Windows 11 24H2 / Canary** | 26100 – 26300+ | **Fully Supported (Target)** | `BridgeStrategy::ProgmanChild` | Validated on host (Build 26300, ThinkPad X1 Carbon Gen 13) |
| **Windows 11 23H2 (Sun Valley 3)**| 22631 | **Fully Supported** | `BridgeStrategy::ProgmanChild` | Tested with Windows App SDK 2.7.0 and Direct3D 11 FLIP_DISCARD |
| **Windows 11 22H2 (Sun Valley 2)**| 22621 | **Fully Supported (MinVersion)** | `BridgeStrategy::ProgmanChild` | Configured as package manifest `MinVersion="10.0.22621.0"` |
| **Windows 11 21H2 (Original)** | 22000 | **Compatible** | `BridgeStrategy::ClassicWorkerW` | `DesktopBridge` tree classification handles classic top-level WorkerW |
| **Windows 10 22H2 / 21H2** | 19044 – 19045 | **Architecture Baseline** | `BridgeStrategy::ClassicWorkerW` | WinUI 3 and .NET 10 support Windows 10 Build 19041+. Native WorkerW sibling supported. |

---

## 2. Hardware Architecture & Platform Requirements

### 2.1 Processor & Architecture
- **x64 (AMD64 / Intel 64):**
  - **Status:** **Native Release Target.**
  - Supported Processors: Intel Core 6th Gen or newer, Intel Core Ultra (Series 1 & 2 Lunar Lake), AMD Ryzen (all generations), AMD Athlon 64-bit.
- **ARM64 (Qualcomm Snapdragon):**
  - **Status:** **Supported via Windows 11 Prism Emulation.**
  - Target Devices: Surface Pro 11, Surface Laptop 7, Lenovo ThinkPad T14s Gen 6, HP OmniBook X, Dell XPS 13 (Snapdragon X Elite / X Plus).
  - Performance: The Windows 11 Prism emulation engine provides near-native execution speed for x64 MSIX applications on ARM64 hardware.
- **x86 (32-bit):**
  - **Status:** **Unsupported.** Microsoft discontinued 32-bit operating systems starting with Windows 11. 32-bit address space (2 GB limit) cannot accommodate 4K video textures and Direct3D 11 swapchain allocations.

### 2.2 Graphics & Media Capabilities
- **Graphics API:** Direct3D 11.1 (Feature Level 11_0 or higher).
- **Driver Model:** WDDM 2.0 or higher.
- **Hardware Video Decode:** Hardware-accelerated H.264 (AVC) and H.265 (HEVC) via DXVA2 / Direct3D 11 DXGI Device Manager.
- **Display Resolution:** Supports standard HD (1080p), Quad HD (1440p), 4K UHD (2160p), Ultrawide (21:9), and Super-Ultrawide (32:9).
- **Multi-Monitor:** Supports independent wallpapers per display or duplicate wallpaper playback.

---

## 3. Required Runtime Dependencies

When installed from the Microsoft Store, all platform dependencies are provisioned automatically by Windows:

| Dependency | Required Version | Delivery Method | Function in NOVA Live |
| :--- | :--- | :--- | :--- |
| **Windows App Runtime** | 2.7.0.0+ | Microsoft Store Package Dependency | Powers WinUI 3 UI controls, Mica backdrop, and AppWindow |
| **.NET Runtime** | 10.0 (x64) | Bundled inside package (Trimmed) | Executes application logic, MVVM, and IPC communication |
| **Microsoft Edge WebView2** | Evergreen Runtime | Windows 11 Inbox Component | Hosts interactive WebGL, 3D model, and parallax wallpaper templates |
| **DirectX / Media Foundation** | Windows 11 Native | Windows Operating System Core | Direct3D 11 hardware presentation and DXVA2 video decoding |

---

## 4. Permission & Security Boundary Summary

NOVA Live operates within the standard Windows application security boundaries:
- **No Administrator Rights:** Runs entirely under standard user credentials. Never requests UAC elevation.
- **No Kernel Drivers:** Uses documented Windows user-mode APIs (`Direct3D 11`, `Media Foundation`, `IDesktopWallpaper`).
- **No Global System Hooks:** Never uses `SetWindowsHookEx` or keyboard/mouse hooks.
- **Local SQLite Storage:** All databases, collections, and configuration reside in `%LOCALAPPDATA%\NOVA Live\`, isolated from other applications.
