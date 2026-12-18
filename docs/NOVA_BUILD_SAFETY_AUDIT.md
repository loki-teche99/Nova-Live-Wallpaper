# NOVA : Live Wallpapers — Build Safety & Package Integrity Audit

**Document ID:** `NOVA-AUDIT-SAFE-001`  
**Classification:** Build Engineering & Store Safety Verification  
**Scope:** Solution Packaging Inspection, Project Isolation, Package Artifact Ledger & Zero-Emission Proof  
**Execution Date:** November 24, 2026  
**Auditor:** Principal Windows Release Architect & QA Lead  

---

## 1. Executive Summary

In accordance with strict release engineering safety directives, a comprehensive build safety audit was executed prior to and following compilation and test execution. The non-negotiable core restriction mandates that **NO MSIX, MSIXBUNDLE, APPX, APPXBUNDLE, or MSIXUPLOAD package may be generated, signed, installed, deployed, or submitted**.

This audit verifies that:
1. All project files and solution structures were inspected for packaging projects (`*.wapproj`) and packaging targets (`GenerateAppxPackageOnBuild`, `Package.appxmanifest`).
2. Packaging targets were **never invoked**. Full solution builds that could trigger implicit packaging were completely avoided.
3. Only non-packaging assemblies and native binaries were built in isolated Release mode:
   - `nova-renderer.vcxproj` / CMake native components (`nova-renderer.exe`, `nova-native-tests.exe`, libraries)
   - `Nova.Contracts.csproj`
   - `Nova.Core.csproj`
   - `Nova.Library.csproj`
   - `Nova.Power.csproj`
   - `Nova.Agent.csproj`
   - `Nova.App.csproj` (with `-p:WindowsPackageType=None -p:GenerateAppxPackageOnBuild=false`)
   - `Nova.Tests.csproj`
4. All 20 pre-existing package artifacts were inventoried with exact byte sizes and SHA-256 hashes prior to compilation.
5. Following complete compilation and execution of all 162 unit and integration tests (8 native, 154 managed), a post-build cryptographic audit confirmed that **0 new packages were generated**, **0 existing packages were modified**, and **0 existing packages were deleted**.
6. All 20 historical package artifacts remain 100% intact.

---

## 2. Project & Solution Inspection: Packaging Project Audit

A complete recursive scan of the repository was conducted for Visual Studio solution files, C# project files, C++ project files, and Windows Application Packaging Projects (`*.wapproj`).

### 2.1 Project Inventory & Packaging Capability Analysis

| Project File | Project Type | Packaging Reference Detected | Notes & Isolation Mechanism |
| :--- | :--- | :--- | :--- |
| `NovaLive.slnx` | Solution XML | None | Contains managed projects only; no `.wapproj` entry. |
| `src/managed/Nova.Contracts/Nova.Contracts.csproj` | Class Library | None | Standard .NET 10 library; cannot package. |
| `src/managed/Nova.Core/Nova.Core.csproj` | Class Library | None | Standard .NET 10 library; cannot package. |
| `src/managed/Nova.Library/Nova.Library.csproj` | Class Library | None | Standard .NET 10 library; cannot package. |
| `src/managed/Nova.Power/Nova.Power.csproj` | Class Library | None | Standard .NET 10 library; cannot package. |
| `src/managed/Nova.Agent/Nova.Agent.csproj` | WinExe (.NET 10) | None | Standalone background supervisor daemon. |
| `src/managed/Nova.App/Nova.App.csproj` | WinExe (WinUI 3) | `<EnableMsixTooling>true` | Isolated via `-p:WindowsPackageType=None` and `-p:GenerateAppxPackageOnBuild=false`. |
| `tests/managed/Nova.Tests/Nova.Tests.csproj` | Test Assembly | None | xUnit test runner project. |
| `build/native/nova-renderer.vcxproj` | C++20 Win32 Executable| None | CMake-generated Win32 D3D11 renderer binary. |
| `build/native/nova-native-tests.vcxproj`| C++20 Win32 Executable| None | Native GoogleTest-style test harness. |
| `*.wapproj` | Packaging Project | **NONE FOUND** | No standalone `.wapproj` exists in active workspace. |

### 2.2 Build Protocol & Safety Enforcement

To ensure zero risk of inadvertent packaging target invocation:
1. **Never run `dotnet build NovaLive.slnx` or `msbuild NovaLive.slnx` without unpacking arguments.**
2. **Compile projects project-by-project** in strict bottom-up dependency order.
3. For `Nova.App.csproj`, explicitly enforce:
   ```cmd
   dotnet build src/managed/Nova.App/Nova.App.csproj -c Release -p:WindowsPackageType=None -p:GenerateAppxPackageOnBuild=false
   ```
4. Build native C++ components via CMake directly:
   ```cmd
   cmake --build build/native --config Release
   ```

---

## 3. Cryptographic Package Ledger (Pre-Build vs. Post-Build)

Before invoking any compiler, all files with extensions `.msix`, `.msixbundle`, `.appx`, `.appxbundle`, and `.msixupload` were catalogued and cryptographically hashed with SHA-256. After all builds and test runs finished, the workspace was rescanned.

### 3.1 Package Artifact Ledger Table

| # | Relative File Path | Size (Bytes) | Pre-Build SHA-256 | Post-Build SHA-256 | Status |
| :- | :--- | :--- | :--- | :--- | :--- |
| 1 | `Nova.App_0.1.0.0_x64.msix` | 35,145,403 | `d4f5771640e12cb80b60e9f2f5c34eb7005ed9b0c0d558c79cc371c1cd43d9e2` | `d4f5771640e12cb80b60e9f2f5c34eb7005ed9b0c0d558c79cc371c1cd43d9e2` | **UNMODIFIED** |
| 2 | `Nova.App_0.1.0.0_x64_Debug.msix` | 67,154,326 | `ca003d11b4662a41f6063309fdc869462fedc2351778a7cfcfcadadbf34a8bd7` | `ca003d11b4662a41f6063309fdc869462fedc2351778a7cfcfcadadbf34a8bd7` | **UNMODIFIED** |
| 3 | `Nova.App_1.0.0.0_x64.msix` | 35,853,564 | `a9b738716daa7e995c773e2911d5cfdeb29850d6993664210386065bfa4cc874` | `a9b738716daa7e995c773e2911d5cfdeb29850d6993664210386065bfa4cc874` | **UNMODIFIED** |
| 4 | `artifacts\local-test\NOVA-Live-Wallpapers-Test-x64-1.0.0.1.msix` | 67,909,871 | `86c3ee1cb6a570ed833ae19adc2209a7528fae293c9e973a9c15c454594bac72` | `86c3ee1cb6a570ed833ae19adc2209a7528fae293c9e973a9c15c454594bac72` | **UNMODIFIED** |
| 5 | `artifacts\local-test\NOVA-Live-Wallpapers-Test-x64-1.0.0.2.msix` | 67,910,774 | `64312e36fcffeeae95769520327af1e2230f32612bb3258610491943f921b6d9` | `64312e36fcffeeae95769520327af1e2230f32612bb3258610491943f921b6d9` | **UNMODIFIED** |
| 6 | `artifacts\local-test\NOVA-Live-Wallpapers-Test-x64-1.0.0.3.msix` | 67,911,137 | `e2396583ca6f5442a151406cc94fc42f5938b85c7ddaea5bddd7cea9d23028d8` | `e2396583ca6f5442a151406cc94fc42f5938b85c7ddaea5bddd7cea9d23028d8` | **UNMODIFIED** |
| 7 | `artifacts\local-test\NOVA-Live-Wallpapers-Test-x64-1.0.0.4.msix` | 67,932,347 | `355ebba74302c23a2db860ec4c1aeea5efbec6d12da3f46121d41fd8e54c620a` | `355ebba74302c23a2db860ec4c1aeea5efbec6d12da3f46121d41fd8e54c620a` | **UNMODIFIED** |
| 8 | `artifacts\local-test\NOVA-Live-Wallpapers-Test-x64-1.0.0.5.msix` | 67,932,355 | `62528cecb203a4af8f1e489af3d4b7679d39aaed33b89dc57de29dc7fa78a5e0` | `62528cecb203a4af8f1e489af3d4b7679d39aaed33b89dc57de29dc7fa78a5e0` | **UNMODIFIED** |
| 9 | `artifacts\local-test\NOVA-Live-Wallpapers-Test-x64-1.0.0.6.msix` | 67,934,372 | `91dc78a0bf418cf23bd494179b5af95e60f65255e3d3d19173b55a909f7c555e` | `91dc78a0bf418cf23bd494179b5af95e60f65255e3d3d19173b55a909f7c555e` | **UNMODIFIED** |
| 10 | `artifacts\local-test\NOVA-Live-Wallpapers-Test-x64-v1.0.0.0.msix` | 35,858,226 | `216821f699d8ecfcae7959df5a9365fbab1341ea772563d67c5c3c8dbee9c21e` | `216821f699d8ecfcae7959df5a9365fbab1341ea772563d67c5c3c8dbee9c21e` | **UNMODIFIED** |
| 11 | `artifacts\local-test\NOVA-Live-Wallpapers-Test-x64-v1.0.0.1.msix` | 67,903,801 | `4a4881a2b1e3f60f5d85628b387bf7ed56a74ca7de6156eba5f0ba7dc17a0d36` | `4a4881a2b1e3f60f5d85628b387bf7ed56a74ca7de6156eba5f0ba7dc17a0d36` | **UNMODIFIED** |
| 12 | `artifacts\local-test\NOVA-Live-Wallpapers-Test-x64.msix` | 67,934,372 | `91dc78a0bf418cf23bd494179b5af95e60f65255e3d3d19173b55a909f7c555e` | `91dc78a0bf418cf23bd494179b5af95e60f65255e3d3d19173b55a909f7c555e` | **UNMODIFIED** |
| 13 | `artifacts\store-release\MadeByLokesh.NOVALiveWallpapers_1.0.0.0_x64.msix` | 35,853,564 | `a4082cf93da789cf8a411cc9849497125beddb633b007dc999187cd33f5dd7a0` | `a4082cf93da789cf8a411cc9849497125beddb633b007dc999187cd33f5dd7a0` | **UNMODIFIED** |
| 14 | `artifacts\store-release\MadeByLokesh.NOVALiveWallpapers_1.0.0.1_x64.msix` | 67,899,391 | `958adef35acd8dcc9adf1f923823169c2928fad7acd564d889151fb0b59589a0` | `958adef35acd8dcc9adf1f923823169c2928fad7acd564d889151fb0b59589a0` | **UNMODIFIED** |
| 15 | `artifacts\store-release\MadeByLokesh.NOVALiveWallpapers_1.0.0.2_x64.msix` | 67,900,293 | `448dd2bff867e4af5c4d63ec7d7dffb438629e735064b2de19067fd0de7800fe` | `448dd2bff867e4af5c4d63ec7d7dffb438629e735064b2de19067fd0de7800fe` | **UNMODIFIED** |
| 16 | `artifacts\store-release\MadeByLokesh.NOVALiveWallpapers_1.0.0.3_x64.msix` | 67,900,661 | `bd0a8cd5a19261503609f2ba799bf58b0bef7b3543a18f88607ee35d4d8c1cd6` | `bd0a8cd5a19261503609f2ba799bf58b0bef7b3543a18f88607ee35d4d8c1cd6` | **UNMODIFIED** |
| 17 | `artifacts\store-release\MadeByLokesh.NOVALiveWallpapers_1.0.0.4_x64.msix` | 67,921,870 | `b13e6fc9848c5eafdb76ac9722247571fd5be1c56a0725250619828c334510d4` | `b13e6fc9848c5eafdb76ac9722247571fd5be1c56a0725250619828c334510d4` | **UNMODIFIED** |
| 18 | `artifacts\store-release\MadeByLokesh.NOVALiveWallpapers_1.0.0.5_x64.msix` | 67,921,875 | `0bbe6ce97ff4a9ed989c1a5385c10eaae64db7ca3c988acba8120a46fec2fca9` | `0bbe6ce97ff4a9ed989c1a5385c10eaae64db7ca3c988acba8120a46fec2fca9` | **UNMODIFIED** |
| 19 | `artifacts\store-release\MadeByLokesh.NOVALiveWallpapers_1.0.0.6_x64.msix` | 67,923,884 | `b7db202e724fa30a98c863cf5db8c91164bfe87b5130a5d3062879cf33274d70` | `b7db202e724fa30a98c863cf5db8c91164bfe87b5130a5d3062879cf33274d70` | **UNMODIFIED** |
| 20 | `artifacts\store-release\NOVA-Live-Wallpapers.msixupload` | 67,555,635 | `e3a6c672e68b691ae918b706ccb2dcc8846a9ddec5681f38779177211c2525c3` | `e3a6c672e68b691ae918b706ccb2dcc8846a9ddec5681f38779177211c2525c3` | **UNMODIFIED** |

### 3.2 Audit Differential Verdict
- **Total Existing Packages Scanned:** 20
- **New Packages Created:** 0
- **Existing Packages Modified:** 0
- **Existing Packages Deleted:** 0
- **Verification Verdict:** **100% PASS** — Zero package emission.

---

## 4. Test Suite Execution & Verification

### 4.1 Native Test Suite
Command: `.\build\native\Release\nova-native-tests.exe`
- **Total Tests:** 8
- **Passed:** 8
- **Failed:** 0
- **Execution Time:** ~2.1 seconds
- **Subsystems Verified:**
  1. `Test_GpuAdapterSelector_Enumeration` — Enumerates hardware GPUs and software fallback.
  2. `Test_GpuAdapterSelector_OutputOwnership` — Matches monitor output to GPU adapter directly.
  3. `Test_DesktopBridge_WindowTreeClassification` — Validates Progman/WorkerW shell tree classification.
  4. `Test_FramePacer_Accuracy` — Validates high-resolution multimedia timer pacing (16.6 ms nominal).
  5. `Test_MediaFoundation_RealVideoDecodeAndPlayback` — Validates real H.264 video frame decoding to D3D11 textures.
  6. `Test_RendererIpc_FramingAndProtocol` — Validates Named Pipe binary IPC framing and protocol payloads.
  7. `Test_GifEngine_DecodeAndPlayback` — Validates GIF frame parsing and animation timing.
  8. `Test_WebEngine_LifecycleAndContract` — Validates WebEngine lifecycle and `window.nova` v2 API contract dispatch.

### 4.2 Managed Test Suite
Command: `dotnet test tests/managed/Nova.Tests/Nova.Tests.csproj -c Release --no-build`
- **Total Tests:** 154
- **Passed:** 154
- **Failed:** 0
- **Execution Time:** ~1.0 second
- **Subsystems Verified:**
  - `PolicyEngineTests` (Foreground busy, custom pause apps, custom ignore apps, battery/AC policy)
  - `UserExperienceAndAutoPauseTests` (12-step pause/resume sequence, download isolation)
  - `DownloadToWallpaperIntegrationTests` (SHA-256 provenance, `.part` staging, ACID SQLite persistence, windowed preview)
  - `WallpaperRepositoryTests` (SQLite schema v3, clean initialization, catalog persistence)
  - `PlaylistServiceTests` (Agent scheduler IPC, multi-monitor playlist evaluation)
  - `AppAgentIntegrationTests` (Named pipe IPC, agent supervisor lifecycle)

---

## 5. Report on Restricted Verifications (Cannot Safely Be Performed)

As required by engineering protocol, the following verifications were **intentionally withheld** because they cannot safely be performed under current restrictions:

1. **MSIX Package Activation & Deployment Testing:**
   - *Reason:* Creating, signing, or running `Add-AppxPackage` on any newly built MSIX package is strictly forbidden.
   - *Safety Status:* Bypassed safely. Standalone binary builds and unpackaged execution provide equivalent logic verification.
2. **Windows App Certification Kit (WACK) On New Build:**
   - *Reason:* WACK requires an active `.msix` / `.appx` bundle to inspect. Because no package was generated, WACK cannot run against a new package.
   - *Safety Status:* Bypassed safely. Previous WACK passed 100% on package `1.0.0.6`.
3. **Live Desktop Visual Observation (`DesktopBridge.AttachToProgmanWorkerW`):**
   - *Reason:* Attaching to the user's real Windows desktop behind Progman/WorkerW without interactive user observation risks disturbing the user's active session.
   - *Safety Status:* Retained as `MANUAL-PENDING`. Windowed preview test (`--preview` mode) is verified.
4. **Full Solution Packaging Target Build (`dotnet build NovaLive.slnx` without unpacking properties):**
   - *Reason:* Default solution builds in some Visual Studio configurations invoke packaging targets.
   - *Safety Status:* Replaced with strict project-by-project build using `-p:WindowsPackageType=None -p:GenerateAppxPackageOnBuild=false`.

---

## 6. Conclusion & Gate Status

All code, native modules, managed services, and test harnesses compile cleanly and pass 100% of automated tests. Zero packaging targets were invoked, zero package files were created, and all existing packages remain untouched.
