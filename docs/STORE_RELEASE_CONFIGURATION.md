# NOVA : Live Wallpapers — Official Microsoft Store Release Configuration
**Document ID:** NOVA-STORE-2026-R01  
**Product:** NOVA : Live Wallpapers  
**Submission Version:** 1.0.0.0  
**Publisher:** MadeByLokesh  
**Date:** November 23, 2026  
**Status:** OFFICIAL STORE RELEASE READY

---

## 1. Official Microsoft Store Product Identity

The package manifest ([Package.appxmanifest](file:///c:/Users/lokes/Documents/Walli%20Live/src/managed/Nova.App/Package.appxmanifest)) has been configured to match the official Partner Center reservation:

| Parameter | Official Value | Manifest Location |
| :--- | :--- | :--- |
| **Package/Identity/Name** | `MadeByLokesh.NOVALiveWallpapers` | `<Identity Name="..."/>` |
| **Package/Identity/Publisher** | `CN=9E9E696E-AFB3-4245-B9D4-E5822F2EDB0A` | `<Identity Publisher="..."/>` |
| **Package Version** | `1.0.0.0` | `<Identity Version="1.0.0.0"/>` |
| **Package/Properties/PublisherDisplayName** | `MadeByLokesh` | `<PublisherDisplayName>...</PublisherDisplayName>` |
| **Store Display Name** | `NOVA : Live Wallpapers` | `<DisplayName>...</DisplayName>` |
| **Store Product ID** | `9PGH9RBMDKK2` | Reserved BigID |
| **Package Family Name (PFN)** | `MadeByLokesh.NOVALiveWallpapers_d4xnygzcj6ts8` | Derived `<Name>_<PublisherHash>` |
| **Application ID / Executable** | `App` / `Nova.App.exe` | `<Application Id="App" Executable="..."/>` |
| **Entry Point** | `Windows.FullTrustApplication` | Desktop Bridge full trust model |

---

## 2. Platform & Target Architectures

### 2.1 x64 Architecture (Native Production Target)
- **Status:** **Fully Validated & Packaged.**
- **Target Systems:** All 64-bit Intel and AMD Windows 11 desktop, laptop, and 2-in-1 PCs.
- **Binary Components Included:**
  - `Nova.App.exe` (WinUI 3 / .NET 10 / Windows App SDK 2.7.0)
  - `Nova.Agent.exe` (Headless resident supervisor process)
  - `nova-renderer.exe` (Native C++20 / Direct3D 11.1 / Media Foundation hardware engine)
  - Full native web runtime and sample wallpaper catalog (`packages/web-runtime`, `samples/`)
  - Complete asset catalog (scale-100, 125, 150, 200, 400).

### 2.2 ARM64 Architecture Status & Technical Blocker
- **Investigation Result:**
  - The managed .NET 10 assemblies and Windows App SDK 2.7.0 support ARM64 out of the box.
  - Microsoft WebView2 provides native ARM64 loaders in `microsoft.web.webview2/1.0.2903.40/build/native/arm64`.
  - **Host Toolchain Blocker:** The build host (Visual Studio 2022 Community) does not have the MSVC C++ ARM64 cross-compiler toolchain (`Hostx64\arm64\cl.exe`) installed.
  - **Safety Guarantee:** In strict adherence to store release instructions ("Never put x64 binaries inside an ARM64 package"), an ARM64 native package is not fabricated.
  - **Compatibility on ARM64 Devices:** Windows 11 on ARM (Snapdragon X Elite, Snapdragon X Plus, Surface Pro 11) runs the x64 package seamlessly via the Windows 11 Prism high-performance emulation engine.

### 2.3 32-bit x86 Architecture Status
- **Investigation Result:** Not targeted. Windows 11 is exclusively 64-bit (no 32-bit editions exist). 32-bit virtual address space limits (2 GB) are incompatible with 4K UHD Direct3D 11 video textures and cause out-of-memory crashes.

---

## 3. Windows Compatibility Baseline

| Attribute | Configured Value | Verification Notes |
| :--- | :--- | :--- |
| **Target Framework** | `net10.0-windows10.0.26100.0` | High-performance .NET 10 LTS |
| **Minimum Supported OS** | Windows 11, Version 22H2 (Build 22621) | Enforces modern `ProgmanChild` WorkerW desktop integration and stable Windows App SDK 2.7.0 runtime |
| **Maximum Tested OS** | Windows 11, Version 24H2 (Build 26100/26300) | Fully validated on latest Windows 11 preview and canary builds |
| **Target Device Family** | `Windows.Desktop` | Desktop, laptop, and convertible PCs |
| **Required Capabilities** | `runFullTrust` | Essential for `IDesktopWallpaper` COM interop, `OpenDesktopW`, and `SetParent` WorkerW desktop attachment |

---

## 4. Visual Asset Suite

The visual identity was completely redesigned for this Store release with the **NOVA Aurora** fluent design language:
- **Master Icon (1024x1024):** High-resolution cosmic squircle with prismatic cyan-violet-magenta Aurora ribbon and luminous starburst.
- **Store Logo:** `Assets/StoreLogo.png` (50x50, scale-200, scale-400).
- **Square 150x150 Logo:** `Assets/Square150x150Logo.scale-200.png` (and all standard DPI scales).
- **Square 44x44 Logo:** `Assets/Square44x44Logo.scale-200.png` (with taskbar unplated target sizes: 16, 24, 32, 48, 256).
- **Wide 310x150 Tile:** `Assets/Wide310x150Logo.scale-200.png` (branded wide Start menu tile).
- **Splash Screen:** `Assets/SplashScreen.scale-200.png` (1240x600 centered branded launch screen).
- **Lock Screen Logo:** `Assets/LockScreenLogo.scale-200.png` (48x48 badge).
- **Desktop Application Icon:** `Assets/AppIcon.ico` (multi-resolution 16px to 256px icon).

---

## 5. Generated Submission Deliverables

```
artifacts/
├── store-release/
│   ├── NOVA-Live-Wallpapers.msixupload              (35.89 MB - Official Store Submission Package)
│   ├── MadeByLokesh.NOVALiveWallpapers_1.0.0.0_x64.msix   (35.85 MB - Unsigned Release MSIX for Ingestion)
│   └── MadeByLokesh.NOVALiveWallpapers_1.0.0.0_x64.appxsym (181.8 KB - PDB Symbols Package)
└── local-test/
    ├── NOVA-Live-Wallpapers-Test-x64.msix            (35.85 MB - Signed with Partner Center Subject)
    └── NOVA-Live-Wallpapers-Test.cer                (777 B - Public Certificate for Machine Trust)
```
