// Nova.Tests – Wallpaper Studio & Template Export Unit Tests
// Blueprint: Section 15 – Package format (.nova) and Wallpaper Studio, FR-23

using Nova.Core;
using Nova.Library.Services;
using System.Text;
using Xunit;

namespace Nova.Tests;

public sealed class StudioPackageTests : IDisposable
{
    private readonly string _tempDir;

    public StudioPackageTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"nova_studio_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
        }
        catch { }
    }

    [Theory]
    [InlineData("model-viewer", "3D Model Viewer")]
    [InlineData("parallax", "Parallax Depth")]
    [InlineData("audio-reactive", "Audio Visualizer")]
    [InlineData("aurora-particles", "Aurora Ribbons")]
    public void StudioTemplate_BuildAndExtract_RoundTripSucceeds(string templateId, string title)
    {
        var packagePath = Path.Combine(_tempDir, $"{templateId}.nova");
        var extractPath = Path.Combine(_tempDir, $"extracted_{templateId}");

        var manifest = new PackageManifest
        {
            Schema = 1,
            Title = title,
            Kind = "interactive",
            Engine = "web",
            Author = "Studio Tester",
            Version = "1.0.0",
            Entrypoint = "index.html",
            Description = $"Exported template {templateId}"
        };

        var htmlBytes = Encoding.UTF8.GetBytes($"<!DOCTYPE html><html><body><h1>{title}</h1></body></html>");
        var files = new Dictionary<string, byte[]>
        {
            ["index.html"] = htmlBytes
        };

        // 1. Build
        var buildRes = PackageService.BuildPackage(packagePath, manifest, files);
        Assert.True(buildRes.IsSuccess);
        Assert.True(File.Exists(packagePath));

        // 2. Validate
        var valRes = PackageService.ValidatePackage(packagePath);
        Assert.True(valRes.IsSuccess);
        Assert.Equal(title, valRes.Value.Title);
        Assert.Equal("index.html", valRes.Value.Entrypoint);

        // 3. Extract
        var extRes = PackageService.ExtractPackage(packagePath, extractPath);
        Assert.True(extRes.IsSuccess);
        Assert.True(File.Exists(Path.Combine(extractPath, "index.html")));
        Assert.True(File.Exists(Path.Combine(extractPath, "manifest.json")));
    }
}
