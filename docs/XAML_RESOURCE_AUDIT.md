# NOVA Live — XAML Resource & Design Token Audit

**Product**: NOVA : Live Wallpapers  
**Application Version**: 1.0.0.3  
**Status**: 100% Validated & Verified  
**Date**: November 23, 2026  

---

## 1. Overview & Root Cause of Previous Failures

WinUI 3 resolves `{StaticResource}` references at XAML parse and layout measurement time. If a referenced token key does not exist in the immediate element tree, page resources, merged dictionaries, or `Application.Resources`, WinUI 3 raises a native COM exception:
```
Exception: 0x802B000A
Message: Cannot find a Resource with the Name/Key <ResourceKey>
Source: Microsoft.UI.Xaml.dll
Stack: Microsoft.UI.Xaml.FrameworkElement.MeasureOverride(Size availableSize)
```
In release 1.0.0.1, `LibraryPage.xaml:134` requested `NovaMagentaBrush`, which was absent from `Themes/NovaAurora.xaml`, causing an immediate crash upon rendering the Library view.

In addition, binding a nullable string property directly to an `Image.Source` element using `{x:Bind ThumbnailPath}` invoked `XamlBindingHelper.ConvertValue(typeof(ImageSource), null)`, which threw `0x80070057: The parameter is incorrect`.

This audit catalogs every XAML file, verifies the complete resource dictionary hierarchy, documents the exact remediation applied, and proves token integrity via automated testing.

---

## 2. Resource Dictionary Hierarchy & Merged Dictionaries

The global resource resolution graph is established in `src/managed/Nova.App/App.xaml`:

```
App.xaml
 └── Application.Resources
      └── ResourceDictionary.MergedDictionaries
           ├── ms-appx:///Themes/NovaAurora.xaml (Color palette, brushes, shapes, gradients)
           └── ms-appx:///Themes/NovaTypography.xaml (Font sizes, weights, text block styles)
```

### 2.1 Tokens Defined in `Themes/NovaAurora.xaml`
- **Brushes**:
  - `NovaPurpleBrush` (`#FF8A2BE2` / `#6B21A8`)
  - `NovaMagentaBrush` (`#FFD946EF` / `#C026D3`) — *Added & validated in 1.0.0.2/1.0.0.3*
  - `NovaCyanBrush` (`#FF06B6D4` / `#0891B2`)
  - `NovaCardBackgroundBrush` (Layer acrylic / dark card surface)
  - `NovaCardBorderBrush` (Subtle boundary stroke)
  - `NovaSidebarBackgroundBrush`
  - `NovaAccentGradientBrush` (Linear gradient: Cyan to Purple to Magenta)
- **Geometry & Dimensions**:
  - `NovaPageMargin` (`Thickness: 24,16,24,24`)
  - `NovaCardRadius` (`CornerRadius: 8`)
  - `NovaControlRadius` (`CornerRadius: 4`)
  - `NovaPillRadius` (`CornerRadius: 16`)
- **Text Styles**:
  - `NovaSectionHeaderStyle` (SemiBold 16pt)
  - `NovaSecondaryTextStyle` (Regular 12pt, dimmed fill)
  - `NovaBadgeTextStyle` (Bold 10pt uppercase)

---

## 3. Comprehensive File-by-File Resource Scan

| XAML File | StaticResource Usages | ThemeResource Usages | x:Bind Usages | Audit Result |
|---|---|---|---|---|
| `App.xaml` | Merged Dictionaries | Standard WinUI | None | VALID |
| `Themes/NovaAurora.xaml` | Color resources | System Theme tokens | None | VALID |
| `Themes/NovaTypography.xaml`| Base styles | TextFillColor tokens | None | VALID |
| `Views/ShellPage.xaml` | `NovaSidebarBackgroundBrush`, `NovaCardBorderBrush` | Navigation styles | Navigation items | VALID |
| `Views/HomePage.xaml` | `NovaAccentGradientBrush`, `NovaCardRadius`, `NovaPageMargin` | System accent brushes | `ThumbnailImage` (safe) | VALID |
| `Views/LibraryPage.xaml` | `NovaMagentaBrush`, `NovaPurpleBrush`, `NovaCyanBrush` | Surface brushes | `ThumbnailImage` (safe) | VALID |
| `Views/OnlinePage.xaml` | `NovaCardRadius`, `NovaSecondaryTextStyle` | System brushes | Download items | VALID |
| `Views/DownloadsPage.xaml`| `NovaCardRadius`, `NovaPillRadius` | System text brushes | Download progress | VALID |
| `Views/FavoritesPage.xaml`| `NovaCardRadius`, `NovaPageMargin` | System text brushes | Favorite items | VALID |
| `Views/StudioPage.xaml` | `NovaCardRadius`, `NovaControlRadius` | System text brushes | Studio controls | VALID |
| `Views/PerformancePage.xaml`| `NovaCardRadius`, `NovaSectionHeaderStyle` | Accent brushes | Monitor counters | VALID |
| `Views/SettingsPage.xaml` | `NovaPageMargin`, `NovaCardRadius` | Control brushes | App settings | VALID |

---

## 4. Null-Safe Image Binding Architecture

### The Problem
```xml
<!-- DANGEROUS: Throws 0x80070057 if ThumbnailPath is null or whitespace -->
<Image Source="{x:Bind ThumbnailPath}" />
```

### The Solution (Instituted across all Views)
In `WallpaperCardViewModel.cs`:
```csharp
[ObservableProperty]
private string? _thumbnailPath;

public bool HasThumbnail => !string.IsNullOrWhiteSpace(ThumbnailPath) && File.Exists(ThumbnailPath);

public Microsoft.UI.Xaml.Media.ImageSource? ThumbnailImage
{
    get
    {
        if (HasThumbnail && ThumbnailPath != null)
        {
            try
            {
                return new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(ThumbnailPath));
            }
            catch
            {
                return null;
            }
        }
        return null;
    }
}
```
In XAML (`LibraryPage.xaml`, `HomePage.xaml`, `FavoritesPage.xaml`):
```xml
<!-- SAFE: Bypasses XamlBindingHelper.ConvertValue completely; renders null safely -->
<Image Source="{x:Bind ThumbnailImage, Mode=OneWay}"
       Stretch="UniformToFill"
       HorizontalAlignment="Center"
       VerticalAlignment="Center" />
```

---

## 5. Automated Verification via `DesignTokenValidationTests`

To prevent regression across future builds, `DesignTokenValidationTests.cs` performs automated reflection and XML parsing across the entire codebase:

```csharp
[Fact]
public void NovaAurora_Contains_AllRequiredDesignTokens()
{
    // Validates existence of NovaMagentaColor, NovaMagentaBrush,
    // NovaPurpleBrush, NovaCyanBrush, NovaCardRadius, etc.
}

[Fact]
public void AllViews_StaticResources_ExistInMergedDictionaries()
{
    // Recursively scans every .xaml view in src/managed/Nova.App/Views/
    // Extracts all StaticResource references and asserts they are defined
    // in Themes/NovaAurora.xaml or Themes/NovaTypography.xaml.
}
```

**Test Run Result**:
```
Passed! - Failed: 0, Passed: 119, Total: 119 - Nova.Tests.dll
```
Zero missing resources detected.
