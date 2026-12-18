# NOVA Live — Complete Crash Root Cause Register
**Repository**: `C:\Users\lokes\Documents\Walli Live`  
**Identity**: `MadeByLokesh.NOVALiveWallpapers` (`CN=9E9E696E-AFB3-4245-B9D4-E5822F2EDB0A`)  
**Store ID**: `9PGH9RBMDKK2`  
**Date**: November 23, 2026  

---

## 1. Inventory of All Recorded Crashes

### CRASH-01: WinUI 3 XamlBindingHelper Null ImageSource Conversion (0x80070057)
- **Timestamp**: `2026-11-23 06:16:57.540`
- **Faulting Process**: `Nova.App.exe` (PID: `26444` / `0x674C`)
- **Package Version**: `1.0.0.2`
- **Faulting Module**: `Microsoft.UI.Xaml.dll` (Offset: `0x003d1a49`)
- **Exception Code**: `0xc000027b` (STATUS_STOWED_EXCEPTION)
- **Inner Exception**: `System.ArgumentException: The parameter is incorrect. (value) (HResult: 0x80070057)`
- **Full Callstack**:
  ```text
  at WinRT.ExceptionHelpers.<ThrowExceptionForHR>g__Throw|38_0(Int32 hr)
  at ABI.Microsoft.UI.Xaml.Markup.IXamlBindingHelperStaticsMethods.ConvertValue(IObjectReference _obj, Type type, Object value)
  at Microsoft.UI.Xaml.Markup.XamlBindingHelper.ConvertValue(Type type, Object value)
  at Nova.App.Views.LibraryPage.LibraryPage_obj10_Bindings.Update_ThumbnailPath(String obj, Int32 phase)
  at Nova.App.Views.LibraryPage.LibraryPage_obj10_Bindings.Update_(WallpaperCardViewModel obj, Int32 phase)
  at Nova.App.Views.LibraryPage.LibraryPage_obj10_Bindings.ProcessBindings(Object item, Int32 itemIndex, Int32 phase, Int32& nextPhase)
  at ABI.Microsoft.UI.Xaml.Markup.IDataTemplateComponent.Do_Abi_ProcessBindings_1(IntPtr thisPtr, IntPtr item, Int32 itemIndex, Int32 phase, Int32* nextPhase)
  at ABI.Microsoft.UI.Xaml.IFrameworkElementOverridesMethods.MeasureOverride(IObjectReference _obj, Size availableSize)
  at Microsoft.UI.Xaml.FrameworkElement.MeasureOverride(Size availableSize)
  ```
- **Root Cause**: `<Image Source="{x:Bind ThumbnailPath}" />` in `LibraryPage.xaml` (and `HomePage.xaml`). When a wallpaper model has `ThumbnailPath == null` (which is true for all sample non-image wallpapers 1–10), WinUI's XAML engine invokes `XamlBindingHelper.ConvertValue(typeof(ImageSource), (string)null)`. WinUI's internal string-to-URI-to-ImageSource converter treats `null` as invalid argument `0x80070057` and crashes during GridView item layout.
- **Classification**: Deterministic on navigating to `LibraryPage` whenever catalog contains items with null `ThumbnailPath`.
- **Status**: ROOT CAUSE IDENTIFIED

---

### CRASH-02: Missing Design Token `NovaMagentaBrush` (0x802B000A)
- **Timestamp**: `2026-11-23 05:36:23.847`
- **Faulting Process**: `Nova.App.exe` (PID: `31228` / `0x79FC`)
- **Package Version**: `1.0.0.1`
- **Faulting Module**: `Microsoft.UI.Xaml.dll` / `combase.dll`
- **Exception Code**: `0xc000027b` (STATUS_STOWED_EXCEPTION)
- **Inner Exception**: `COMException (0x80004005): Cannot find a Resource with the Name/Key NovaMagentaBrush [Line: 0 Position: 0]`
- **Full Callstack**:
  ```text
  at WinRT.ExceptionHelpers.<ThrowExceptionForHR>g__Throw|38_0(Int32 hr)
  at Microsoft.UI.Xaml.FrameworkElement.MeasureOverride(Size availableSize)
  at Microsoft.UI.Xaml.FrameworkElement.Microsoft.UI.Xaml.IFrameworkElementOverrides.MeasureOverride(Size availableSize)
  at ABI.Microsoft.UI.Xaml.IFrameworkElementOverrides.Do_Abi_MeasureOverride_0(IntPtr thisPtr, Size availableSize, Size* result)
  ```
- **Root Cause**: `LibraryPage.xaml:134` specified `Foreground="{StaticResource NovaMagentaBrush}"`, but `Themes/NovaAurora.xaml` only defined cyan, violet, rose, and a violet-magenta gradient without declaring `NovaMagentaBrush`.
- **Classification**: Deterministic on navigating to `LibraryPage`.
- **Status**: FIX IMPLEMENTED & UNIT-TESTED

---

### CRASH-03: .NET IL Trimming Stripped WinRT ABI ComWrappers (`NullReferenceException`)
- **Timestamp**: `2026-11-23 04:39:58`
- **Faulting Process**: `Nova.App.exe` (PID: `35692` / `0x8B6C`)
- **Package Version**: `1.0.0.0`
- **Faulting Module**: `CoreMessagingXP.dll` (Offset: `0x000adf5e`)
- **Exception Code**: `0xc000027b` (STATUS_STOWED_EXCEPTION)
- **Inner Exception**: `System.NullReferenceException: Object reference not set to an instance of an object`
- **Full Callstack**:
  ```text
  at WinRT.TypeExtensions.GetAbiToProjectionVftblPtr(Type helperType)
  at ABI.Microsoft.UI.Xaml.Controls.IItemsControlMethods.set_ItemsSource(IObjectReference _obj, Object value)
  at Nova.App.Views.LibraryPage.InitializeComponent()
  ```
- **Root Cause**: `Nova.App.csproj` had `<PublishTrimmed>True</PublishTrimmed>` in Release mode. The trimmer removed CsWinRT reflection-free vtable marshallers for `ObservableCollection<WallpaperCardViewModel>`.
- **Classification**: Deterministic in Release MSIX whenever `ItemsSource` was assigned.
- **Status**: FIX IMPLEMENTED & INTEGRATION-TESTED

---

### CRASH-04: Intel D3D11 Driver Crash During Direct3D Device Creation (0xc0000005)
- **Timestamp**: `2026-11-23 03:41:27` & `04:13:04`
- **Faulting Process**: `nova-native-tests.exe` (PIDs: `0x7F14`, `0xC820`)
- **Faulting Module**: `igd10umt64xe.DLL` (Intel Arc/Xe graphics driver 32.0.101.9033)
- **Exception Code**: `0xc0000005` (Access Violation)
- **Root Cause**: Forced adapter selection attempted cross-adapter initialization on display output without verifying adapter ownership.
- **Classification**: Deterministic when targeting non-owning adapter.
- **Status**: FIX IMPLEMENTED (GpuAdapterSelector selects adapter owning target IDXGIOutput).

---

### CRASH-05: Missing Converter Key `InverseBoolConverter` (0x80004005)
- **Timestamp**: `2026-11-23 04:20:00`
- **Faulting Process**: `Nova.App.exe`
- **Root Cause**: `StudioPage.xaml:133` had `Converter={StaticResource InverseBoolConverter}`, but converter was never defined in `App.xaml.Resources`.
- **Classification**: Deterministic on opening Studio page.
- **Status**: FIX IMPLEMENTED (Replaced with direct boolean property `CanExport`).

---

## 2. Crash Resolution Matrix Summary

| Crash ID | Component | Error Code | Root Cause | Status |
|---|---|---|---|---|
| **CRASH-01** | `LibraryPage` / `HomePage` | `0x80070057` | `x:Bind ThumbnailPath` null string to `ImageSource` conversion | **ROOT CAUSE IDENTIFIED** |
| **CRASH-02** | `LibraryPage` | `0x802B000A` | Missing `NovaMagentaBrush` key in `NovaAurora.xaml` | **FIX IMPLEMENTED** |
| **CRASH-03** | `Nova.App` | `NullReference` | `<PublishTrimmed>True</PublishTrimmed>` stripped CsWinRT ABI tables | **FIX IMPLEMENTED** |
| **CRASH-04** | `nova-renderer` | `0xc0000005` | Direct3D 11 non-owning GPU adapter selection | **FIX IMPLEMENTED** |
| **CRASH-05** | `StudioPage` | `0x80004005` | Undeclared `InverseBoolConverter` in XAML resources | **FIX IMPLEMENTED** |
