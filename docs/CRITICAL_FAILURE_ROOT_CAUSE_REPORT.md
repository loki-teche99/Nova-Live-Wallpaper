# NOVA Live — Critical Production Failure Root Cause Report (v1.0.0.2)
**Date**: November 23, 2026  
**Product**: NOVA : Live Wallpapers (`MadeByLokesh.NOVALiveWallpapers`)  
**Package Family**: `MadeByLokesh.NOVALiveWallpapers_d4xnygzcj6ts8`  
**Publisher**: `CN=9E9E696E-AFB3-4245-B9D4-E5822F2EDB0A`  
**Store ID**: `9PGH9RBMDKK2`  
**Installed Target Version**: `1.0.0.2`  

---

## Executive Summary

During release testing of the initial Release MSIX (`1.0.0.0` and `1.0.0.1`), critical defects were observed ranging from empty library collections to application layout crashes. Through Windows Error Reporting (WER) dumps, Serilog diagnostics with PID correlation, and WinUI 3 XAML compiler tracing, all failure mechanisms were root-caused down to exact lines of code, repaired, guarded with automated test suites, and verified in a running `1.0.0.2` MSIX installation.

---

## 1. Confirmed Failure: XAML Layout Crash (0x802B000A in combase.dll)

### Incident & Evidence
- **Fault Module**: `combase.dll`
- **Exception**: `0x802B000A` (`COMException 0x80004005: Cannot find a Resource with the Name/Key NovaMagentaBrush [Line: 0 Position: 0]`)
- **Callstack**:
  ```text
  Microsoft.UI.Xaml.FrameworkElement.MeasureOverride(Size availableSize)
  Microsoft.UI.Xaml.FrameworkElement.Microsoft.UI.Xaml.IFrameworkElementOverrides.MeasureOverride(Size availableSize)
  ABI.Microsoft.UI.Xaml.IFrameworkElementOverrides.Do_Abi_MeasureOverride_0(IntPtr thisPtr, Size availableSize, Size* result)
  ```
- **Timeline in Production Log (`nova-app-20261123.log`)**:
  - `05:32:13.322`: MainWindow initialized and activated successfully.
  - `05:33:00.289`: Wallpaper `pexels-steve-33978455` applied successfully.
  - `05:36:23.847`: User navigated to My Library (`LibraryPage`), triggering XAML layout calculation. The missing brush caused an unhandled XAML layout exception in `combase.dll`.

### Root Cause
1. `src/managed/Nova.App/Views/LibraryPage.xaml:134` specified:
   ```xaml
   <FontIcon Glyph="{x:Bind FavoriteGlyph, Mode=OneWay}"
             FontSize="14"
             Foreground="{StaticResource NovaMagentaBrush}" />
   ```
2. In `src/managed/Nova.App/Themes/NovaAurora.xaml`, the design system defined `NovaCyanBrush`, `NovaVioletBrush`, `NovaRoseBrush`, and the linear gradient `NovaVioletMagentaGradient` (`#FFD946EF`), but `NovaMagentaColor` and `NovaMagentaBrush` were never declared as standalone tokens.
3. When `LibraryPage` was rendered, WinUI's resource groveler could not resolve `NovaMagentaBrush` in the visual tree, causing `combase.dll` to throw `0x802B000A`.

### Resolution & Verification
1. **Added Tokens in `Themes/NovaAurora.xaml`**:
   ```xaml
   <!-- Quaternary accent: NOVA Magenta -->
   <Color x:Key="NovaMagentaColor">#FFD946EF</Color>
   <SolidColorBrush x:Key="NovaMagentaBrush" Color="{StaticResource NovaMagentaColor}" />
   ```
2. **Added Automated Regression Test (`tests/managed/Nova.Tests/DesignTokenValidationTests.cs`)**:
   - Asserts every required color token is present in `NovaAurora.xaml`.
   - Recursively parses all `.xaml` views in `Nova.App` and verifies that every `{StaticResource Nova*}` token is defined in `Themes/NovaAurora.xaml`.
3. **Enhanced Diagnostics**:
   - Added `UnhandledException` pattern recognition in `App.xaml.cs` to capture missing resource keys.
   - Wrapped `ShellPage.Navigate` in try/catch and routed `ContentFrame_NavigationFailed` to structured logging.

---

## 2. Root Cause Analysis of Previous Production Issues (BUG-01 to BUG-06)

| Defect ID | Description | Root Cause | Fix Implemented |
|---|---|---|---|
| **BUG-01 & BUG-04** | Wallpaper Apply false success; desktop unchanged | 1. `WallpaperApplier.cs` passed GDI monitor name `\\.\DISPLAY1` to `IDesktopWallpaper::SetWallpaper`, which requires COM device path `\\?\DISPLAY#...` or `null`, failing with `0x8070057`.<br>2. Error was caught and swallowed with `Result.Ok()`.<br>3. Sample catalog paths were relative and missing on disk. | Mapped monitor keys to `null` for primary/all; added Win32 `SystemParametersInfo(SPI_SETDESKWALLPAPER)` fallback; repaired sample catalog paths; returned honest `Result.Fail`. |
| **BUG-02** | Downloaded wallpapers absent from Downloads | 1. External Chrome intercepted downloads instead of WebView2.<br>2. `DownloadsPage` only queried SQLite in constructor without lifecycle reload. | Kept navigation and downloads inside WebView2 via `NewWindowRequested`; hooked `this.Loaded += (s, e) => ViewModel.LoadDownloads()`. |
| **BUG-03** | Imported wallpapers missing from My Library | `<PublishTrimmed>True</PublishTrimmed>` in Release build stripped CsWinRT ComWrappers metadata for `ObservableCollection<WallpaperCardViewModel>`, throwing `NullReferenceException` on `set_ItemsSource`. | Set `<PublishTrimmed>False</PublishTrimmed>` and `<PublishReadyToRun>False</PublishReadyToRun>` in `Nova.App.csproj`. |
| **BUG-05** | Website tiles on Home opened external Google Chrome | `HomePage.xaml.cs` explicitly called `Windows.System.Launcher.LaunchUriAsync` on tile click. | Rewired tile clicks to in-app `ShellPage.Current.Navigate("Online", url)`. |
| **BUG-06** | Dead buttons (Favorites, Settings, Stop Wallpaper) | `NavigationService` was an unhooked dummy; `FavoritesPage` was an unpopulated mock; `SettingsPage` lacked event bindings; Home lacked a Stop button. | Implemented bidirectional navigation with backstack; authored live Favorites GridView; wired Settings theme switcher and folder openers; added hero Stop Wallpaper control. |

---

## 3. Version Consistency Resolution

- **Symptom**: Installed package version was `1.0.0.1`, but logs showed `Version: 1.0.0.0`.
- **Root Cause**: `App.xaml.cs` logged `Assembly.GetExecutingAssembly().GetName().Version`, which reflected the unconfigured assembly attribute rather than the package manifest version.
- **Fix**: Implemented `App.GetApplicationVersion()` querying `Windows.ApplicationModel.Package.Current.Id.Version` with fallback to assembly version, and synchronized `<Version>1.0.0.2</Version>`, `<AssemblyVersion>1.0.0.2</AssemblyVersion>`, and `<FileVersion>1.0.0.2</FileVersion>` in `Nova.App.csproj`.
- **Live Output**: `[PID:26444] : NOVA Live App starting. Version: 1.0.0.2, Directory: C:\Program Files\WindowsApps\MadeByLokesh.NOVALiveWallpapers_1.0.0.2_x64__d4xnygzcj6ts8\`
