# NOVA Live — Installed MSIX Regression Report (v1.0.0.0 vs v1.0.0.1 vs v1.0.0.2)
**Application**: NOVA : Live Wallpapers  
**Package Identity**: `MadeByLokesh.NOVALiveWallpapers`  
**Publisher**: `CN=9E9E696E-AFB3-4245-B9D4-E5822F2EDB0A`  
**Store ID**: `9PGH9RBMDKK2`  
**Date**: November 23, 2026  

---

## 1. Version Comparison Matrix

| Attribute / Verification Check | Initial Release `1.0.0.0` | Hotfix `1.0.0.1` | Final Validated Release `1.0.0.2` |
|---|---|---|---|
| **Package File Size** | 35.8 MB (Trimming enabled) | 67.8 MB (Full runtime) | 67.9 MB (Full runtime + tokens) |
| **Trimming Configuration** | `<PublishTrimmed>True</PublishTrimmed>` (Broken) | `<PublishTrimmed>False</PublishTrimmed>` | `<PublishTrimmed>False</PublishTrimmed>` |
| **Library List Loading** | ❌ NullReferenceException at `GetAbiToProjectionVftblPtr` | ❌ 0x802B000A Missing `NovaMagentaBrush` | ✅ Renders smoothly with thumbnails and icons |
| **Static Wallpaper Apply** | ❌ False success (monitor key `0x80070057`) | ✅ Desktop changed (`pexels-steve`) | ✅ Verified with dual COM & Win32 delivery |
| **In-App Browser Tiles** | ❌ Opened external Google Chrome | ✅ Navigates inside WebView2 | ✅ Navigates inside WebView2 |
| **Downloads Page** | ❌ Empty; files went to Chrome | ✅ Staged and hooked to `this.Loaded` | ✅ Staged with responsive action buttons |
| **Navigation & Dead Buttons** | ❌ Dead stubs on Favorites & Settings | ✅ Fully wired; Settings functional | ✅ Fully wired with structured error logging |
| **XAML Design Tokens** | ❌ Missing `NovaMagentaBrush` | ❌ Missing `NovaMagentaBrush` | ✅ Complete token set + automated test |
| **Reported Log Version** | `Version: 1.0.0.0` | `Version: 1.0.0.0` (mismatch) | ✅ `Version: 1.0.0.2` (exact match) |
| **Overall Test Suite** | 88 tests passing | 102 tests passing | **122 tests passing (114 managed + 8 native)** |
| **Installed Live Status** | Broken / Crashed | Crashed on Library layout | **Running stably (PID 26444, Responding: True)** |

---

## 2. Artifacts Produced

The following production artifacts are generated and located on disk:

1. **Store Submission Package**:
   [NOVA-Live-Wallpapers.msixupload](file:///C:/Users/lokes/Documents/Walli%20Live/artifacts/store-release/NOVA-Live-Wallpapers.msixupload) (`67,530,030 bytes`)
2. **Unsigned Store Release MSIX**:
   [MadeByLokesh.NOVALiveWallpapers_1.0.0.2_x64.msix](file:///C:/Users/lokes/Documents/Walli%20Live/artifacts/store-release/MadeByLokesh.NOVALiveWallpapers_1.0.0.2_x64.msix) (`67,900,293 bytes`)
3. **Symbol Package**:
   [MadeByLokesh.NOVALiveWallpapers_1.0.0.2_x64.appxsym](file:///C:/Users/lokes/Documents/Walli%20Live/artifacts/store-release/MadeByLokesh.NOVALiveWallpapers_1.0.0.2_x64.appxsym) (`197,521 bytes`)
4. **Dev-Signed Local Test MSIX (Current Test Package)**:
   [NOVA-Live-Wallpapers-Test-x64.msix](file:///C:/Users/lokes/Documents/Walli%20Live/artifacts/local-test/NOVA-Live-Wallpapers-Test-x64.msix)
5. **Versioned Signed Local Test MSIX**:
   [NOVA-Live-Wallpapers-Test-x64-1.0.0.2.msix](file:///C:/Users/lokes/Documents/Walli%20Live/artifacts/local-test/NOVA-Live-Wallpapers-Test-x64-1.0.0.2.msix)
6. **Local Machine Trust Certificate**:
   [NOVA-Live-Wallpapers-Test.cer](file:///C:/Users/lokes/Documents/Walli%20Live/artifacts/local-test/NOVA-Live-Wallpapers-Test.cer)

---

## 3. Preserved State & Compatibility

- **User LocalState Data**: Preserved at `%LOCALAPPDATA%\Packages\MadeByLokesh.NOVALiveWallpapers_d4xnygzcj6ts8\LocalState\`.
- **Database & Library**: Preserved at `%LOCALAPPDATA%\NOVA Live\nova.db` and `%LOCALAPPDATA%\NOVA Live\Library\`. User's imported wallpapers (`pexels-steve-33978455.jpg`, etc.) remain intact and registered.
- **Partner Center Identity**: Unchanged:
  - Identity Name: `MadeByLokesh.NOVALiveWallpapers`
  - Publisher: `CN=9E9E696E-AFB3-4245-B9D4-E5822F2EDB0A`
  - Publisher Display Name: `MadeByLokesh`
  - Display Name: `NOVA : Live Wallpapers`
  - Store ID: `9PGH9RBMDKK2`
  - Family Name: `MadeByLokesh.NOVALiveWallpapers_d4xnygzcj6ts8`
