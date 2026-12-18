// Nova.App – Wallpaper Studio ViewModel
// Blueprint: Section 15 – Wallpaper Studio and .nova packages, FR-23

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nova.Core;
using Nova.Library.Services;
using System.Collections.ObjectModel;
using System.Text;

namespace Nova.App.ViewModels;

public sealed record StudioTemplateItem(
    string Id,
    string Name,
    string Engine,
    string Description,
    string IconGlyph);

public sealed partial class StudioViewModel : ObservableObject
{
    private readonly ILibraryService? _libraryService;

    [ObservableProperty]
    public partial ObservableCollection<StudioTemplateItem> Templates { get; set; } = new();

    [ObservableProperty]
    public partial StudioTemplateItem? SelectedTemplate { get; set; }

    [ObservableProperty]
    public partial string WallpaperTitle { get; set; } = "My Custom Wallpaper";

    [ObservableProperty]
    public partial string Author { get; set; } = "NOVA Creator";

    [ObservableProperty]
    public partial double AnimationSpeed { get; set; } = 1.0;

    [ObservableProperty]
    public partial double Intensity { get; set; } = 0.8;

    [ObservableProperty]
    public partial string PrimaryColorHex { get; set; } = "#8b5cf6";

    [ObservableProperty]
    public partial string AccentColorHex { get; set; } = "#06b6d4";

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanExport))]
    public partial bool IsExporting { get; set; }

    public bool CanExport => !IsExporting;

    [ObservableProperty]
    public partial string LastExportPath { get; set; } = string.Empty;

    public StudioViewModel(ILibraryService? libraryService = null)
    {
        _libraryService = libraryService;

        Templates.Add(new StudioTemplateItem(
            "model-viewer",
            "3D Model & Mesh Viewer",
            "web",
            "Interactive 3D geometry and mesh rendered with real-time lighting and orbit controls.",
            "\uE8A9"));

        Templates.Add(new StudioTemplateItem(
            "parallax",
            "Parallax & Multi-Layer Depth",
            "web",
            "Dynamic 4-plane depth field reacting to cursor physics and motion.",
            "\uEB42"));

        Templates.Add(new StudioTemplateItem(
            "audio-reactive",
            "Audio-Reactive Spectrum Pulse",
            "web",
            "Luminous audio-reactive circular visualizer and orbiting particle field.",
            "\uE8D6"));

        Templates.Add(new StudioTemplateItem(
            "aurora-particles",
            "Aurora Waves & Plasma",
            "web",
            "Luminous flowing Aurora Borealis ribbons with mouse interaction.",
            "\uE790"));

        SelectedTemplate = Templates[0];
    }

    [RelayCommand]
    public async Task ExportPackageAsync()
    {
        if (SelectedTemplate == null)
        {
            StatusMessage = "Please select a template first.";
            return;
        }

        if (string.IsNullOrWhiteSpace(WallpaperTitle))
        {
            StatusMessage = "Please enter a wallpaper title.";
            return;
        }

        IsExporting = true;
        StatusMessage = "Compiling and packaging .nova archive...";

        try
        {
            var templatePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "packages", "web-runtime", $"{SelectedTemplate.Id}.html");
            if (!File.Exists(templatePath))
            {
                // Fallback to project source location if running in dev environment
                var devPath = Path.Combine(Directory.GetCurrentDirectory(), "packages", "web-runtime", $"{SelectedTemplate.Id}.html");
                if (File.Exists(devPath))
                {
                    templatePath = devPath;
                }
            }

            string htmlContent;
            if (File.Exists(templatePath))
            {
                htmlContent = await File.ReadAllTextAsync(templatePath);
            }
            else
            {
                htmlContent = $@"<!DOCTYPE html>
<html>
<head><title>{WallpaperTitle}</title></head>
<body style='margin:0;background:#0f172a;color:#f8fafc;display:flex;align-items:center;justify-content:center;height:100vh;'>
  <div style='text-align:center;'>
    <h1 style='font-family:sans-serif;'>{WallpaperTitle}</h1>
    <p>Powered by NOVA Live Web Engine &bull; {SelectedTemplate.Name}</p>
  </div>
</body>
</html>";
            }

            var exportDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "NOVA Wallpapers");
            Directory.CreateDirectory(exportDir);

            var safeTitle = string.Join("_", WallpaperTitle.Split(Path.GetInvalidFileNameChars()));
            var outPath = Path.Combine(exportDir, $"{safeTitle}.nova");

            var manifest = new PackageManifest
            {
                Schema = 1,
                Title = WallpaperTitle,
                Kind = "interactive",
                Engine = SelectedTemplate.Engine,
                Author = string.IsNullOrWhiteSpace(Author) ? "NOVA Creator" : Author,
                Version = "1.0.0",
                Entrypoint = "index.html",
                Description = $"{SelectedTemplate.Name} built in NOVA Wallpaper Studio."
            };

            var files = new Dictionary<string, byte[]>
            {
                ["index.html"] = Encoding.UTF8.GetBytes(htmlContent)
            };

            var buildRes = PackageService.BuildPackage(outPath, manifest, files);
            if (buildRes.IsFailure)
            {
                StatusMessage = $"Build failed: {buildRes.Error.Message}";
                return;
            }

            // Verify package round-trip
            var valRes = PackageService.ValidatePackage(outPath);
            if (valRes.IsFailure)
            {
                StatusMessage = $"Validation failed: {valRes.Error.Message}";
                return;
            }

            LastExportPath = outPath;
            StatusMessage = $"Successfully exported to: {Path.GetFileName(outPath)}";

            // Automatically import into library if library service is available
            if (_libraryService != null)
            {
                await _libraryService.ImportFileAsync(outPath);
                StatusMessage += " (Imported into My Library!)";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Export error: {ex.Message}";
        }
        finally
        {
            IsExporting = false;
        }
    }
}
