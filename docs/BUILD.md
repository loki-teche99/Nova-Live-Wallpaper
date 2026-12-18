# NOVA Live — Build and Packaging Guide

> Last updated: 2026-11-23

## Toolchain Baseline

| Component | Verified Version | Status |
|---|---|---|
| Operating System | Windows 11 Pro 64-bit (Build 26300) | RUN-VERIFIED |
| .NET SDK | 10.0.401 | RUN-VERIFIED |
| Windows App SDK | 2.7.0 (Stable) | BUILT |
| Windows SDK Build Tools | 10.0.28000.2957 | BUILT |
| WinApp CLI | 0.8.0 | RUN-VERIFIED |
| CMake | 4.4.4 | RUN-VERIFIED |
| MSVC | 14.44.35207 | RUN-VERIFIED |
| WebView2 Runtime | 157.0.4341.60 | RUN-VERIFIED |
| Git | 2.53.0 | RUN-VERIFIED |

---

## Package References

### Nova.App (`src/managed/Nova.App/Nova.App.csproj`)
- `Microsoft.WindowsAppSDK` — `2.7.0` (Stable)
- `Microsoft.Windows.SDK.BuildTools` — `10.0.28000.2957`
- `Microsoft.Windows.SDK.BuildTools.WinApp` — `0.8.0`
- `CommunityToolkit.Mvvm` — `8.4.2`
- `Microsoft.Extensions.DependencyInjection` — `10.0.0`
- `Microsoft.Extensions.Logging` — `10.0.0`
- `Serilog` — `4.2.0`
- `Serilog.Extensions.Logging` — `9.0.0`
- `Serilog.Sinks.File` — `6.0.0`

### Nova.Library (`src/managed/Nova.Library/Nova.Library.csproj`)
- `Microsoft.Data.Sqlite` — `11.0.0`

### Nova.Agent (`src/managed/Nova.Agent/Nova.Agent.csproj`)
- `Serilog` — `4.2.0`
- `Serilog.Sinks.Console` — `6.0.0`
- `Serilog.Sinks.File` — `6.0.0`

### Nova.Tests (`tests/managed/Nova.Tests/Nova.Tests.csproj`)
- `xunit` — `2.9.3`
- `xunit.runner.visualstudio` — `3.1.4`
- `Microsoft.NET.Test.Sdk` — `17.14.1`

---

## Build Commands

### 1. Restore All Solution Projects
```powershell
dotnet restore NovaLive.slnx
```
**Result**: 7 of 7 projects restored cleanly with 0 errors.

### 2. Full Solution Debug Build
```powershell
dotnet build NovaLive.slnx -c Debug
```
**Result**:
- `Nova.Contracts -> bin\Debug\net10.0\Nova.Contracts.dll`
- `Nova.Core -> bin\Debug\net10.0\Nova.Core.dll`
- `Nova.Power -> bin\Debug\net10.0\Nova.Power.dll`
- `Nova.Library -> bin\Debug\net10.0\Nova.Library.dll`
- `Nova.Agent -> bin\Debug\net10.0\Nova.Agent.dll`
- `Nova.Tests -> bin\Debug\net10.0\Nova.Tests.dll`
- `Nova.App -> bin\x64\Debug\net10.0-windows10.0.26100.0\win-x64\Nova.App.dll`
**Outcome**: `Build succeeded. 0 Warning(s). 0 Error(s).`

### 3. Automated Test Suite
```powershell
dotnet test NovaLive.slnx -c Debug --logger "console;verbosity=detailed"
```
**Result**:
```
Total tests: 24
     Passed: 24
     Failed: 0
    Skipped: 0
 Total time: 0.90 Seconds
```

### 4. Running the WinUI Application
```powershell
winapp run src/managed/Nova.App --detach
```
**Result**:
- Package registered: `NovaLive.WallpaperApp_c2hjdas3mp2j4`
- AUMID: `NovaLive.WallpaperApp_c2hjdas3mp2j4!App`
- Compiled XAML matched on disk.
- Process runs with package identity and Mica backdrop.

### 5. Packaging into MSIX
```powershell
winapp package src/managed/Nova.App/Nova.App.csproj -c Debug --no-sign
```
**Result**:
- Output: `Nova.App_0.1.0.0_x64_Debug.msix`
- Size: ~67 MB
- Validated: Full unsigned loose/MSIX layout generated without external signing requirements.
