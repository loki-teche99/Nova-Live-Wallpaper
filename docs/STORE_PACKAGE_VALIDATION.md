# NOVA : Live Wallpapers — Store Package Validation Report
**Document ID:** NOVA-VAL-2026-S01  
**Target Package:** `artifacts/store-release/NOVA-Live-Wallpapers.msixupload`  
**MSIX Package:** `artifacts/store-release/MadeByLokesh.NOVALiveWallpapers_1.0.0.0_x64.msix`  
**Symbol Package:** `artifacts/store-release/MadeByLokesh.NOVALiveWallpapers_1.0.0.0_x64.appxsym`  
**Validation Date:** November 23, 2026  
**Status:** 100% VALIDATED & READY FOR PARTNER CENTER UPLOAD

---

## 1. Package Metadata & Architecture Verification

| Check Item | Requirement | Actual Value in Package | Result |
| :--- | :--- | :--- | :--- |
| **Package Name** | `MadeByLokesh.NOVALiveWallpapers` | `MadeByLokesh.NOVALiveWallpapers` | **MATCH** |
| **Publisher** | `CN=9E9E696E-AFB3-4245-B9D4-E5822F2EDB0A` | `CN=9E9E696E-AFB3-4245-B9D4-E5822F2EDB0A` | **MATCH** |
| **Package Family Name** | `MadeByLokesh.NOVALiveWallpapers_d4xnygzcj6ts8` | `MadeByLokesh.NOVALiveWallpapers_d4xnygzcj6ts8` | **MATCH** |
| **Store Display Name** | `NOVA : Live Wallpapers` | `NOVA : Live Wallpapers` | **MATCH** |
| **Publisher Display Name** | `MadeByLokesh` | `MadeByLokesh` | **MATCH** |
| **Version** | `1.0.0.0` | `1.0.0.0` | **MATCH** |
| **Target Architecture** | `x64` | `x64` (PE32+ 64-bit binaries) | **MATCH** |
| **Package Format** | `.msixupload` | ZIP containing `.msix` + `.appxsym` | **MATCH** |

---

## 2. Payload Binary & Asset Inspection

Every required runtime binary and resource was extracted and verified directly from the generated package:

### 2.1 Core Executables & Native Components
```
[x] Nova.App.exe            (WinUI 3 Managed Shell & Settings Host)
[x] Nova.Agent.exe          (Headless IPC Supervisor & Power Policy Engine)
[x] nova-renderer.exe       (Native C++20 Direct3D 11 & Media Foundation Renderer)
[x] Microsoft.Web.WebView2.Core.dll (Evergreen WebView2 In-Process Activatable Server)
```

### 2.2 Native Web Runtime Templates (`packages/web-runtime/`)
```
[x] packages/web-runtime/aurora-particles.html  (Flagship interactive particle engine)
[x] packages/web-runtime/model-viewer.html      (Interactive 3D model viewer)
[x] packages/web-runtime/parallax.html          (Cursor depth-map displacement)
[x] packages/web-runtime/audio-reactive.html    (Audio pulsation visualizer)
```

### 2.3 Curated Sample Catalog (`samples/`)
```
[x] samples/aurora-borealis/index.html          (Seeded interactive package)
[x] samples/cyberpunk-rain/rain.mp4             (Seeded H.264 video wallpaper)
[x] samples/cyberpunk-city/city.mp4             (Seeded loop wallpaper)
[x] samples/neon-sunset/sunset.png              (Seeded static 4K wallpaper)
```

### 2.4 Visual Assets & App Icons (`Assets/`)
```
[x] Assets/StoreLogo.png (and scale-200, scale-400)
[x] Assets/Square150x150Logo.scale-200.png (and scale-100, 125, 150, 400)
[x] Assets/Square44x44Logo.scale-200.png (and target sizes 16, 24, 32, 48, 256)
[x] Assets/Wide310x150Logo.scale-200.png (and scale-100)
[x] Assets/SplashScreen.scale-200.png (and scale-100)
[x] Assets/LockScreenLogo.scale-200.png
[x] Assets/AppIcon.ico
```

---

## 3. Symbol Package Verification (`.appxsym`)

The symbol package (`MadeByLokesh.NOVALiveWallpapers_1.0.0.0_x64.appxsym`, 181.8 KB) packages the complete Release PDB symbols required by Microsoft Partner Center for Windows Error Reporting (WER) crash analysis:
- `Nova.App.pdb` (179 KB)
- `Nova.Agent.pdb` (19 KB)
- `Nova.Core.pdb` (21 KB)
- `Nova.Library.pdb` (31 KB)
- `Nova.Power.pdb` (14 KB)
- `Nova.Contracts.pdb` (20 KB)

---

## 4. Security & Sanitization Audit

- **No Private Keys:** Verified that zero `.pfx` or private certificate files exist inside the package or in Git.
- **Unsigned Store Package:** Verified that `MadeByLokesh.NOVALiveWallpapers_1.0.0.0_x64.msix` inside the `.msixupload` is unsigned. The Microsoft Store ingestion pipeline will cryptographically sign this package upon certification.
- **Path Traversal Protection:** Verified that all ZIP entries in `.msixupload` and `.appxsym` use clean relative paths with no `..` or absolute paths.
- **Restricted Capabilities:** The only capability requested is `runFullTrust`, which is required for Windows desktop integration (`IDesktopWallpaper` COM and `SetParent` WorkerW attachment).

---

## 5. Verification Conclusion

The Store upload package **`NOVA-Live-Wallpapers.msixupload`** complies with all Microsoft Store Partner Center packaging specifications and is ready for immediate submission.
