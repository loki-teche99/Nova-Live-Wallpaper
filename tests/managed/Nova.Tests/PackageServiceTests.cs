// Nova.Tests – PackageService (.nova) Format and Security Tests
// Blueprint: Section 15 – Package format (.nova) and Wallpaper Studio, Security T-16, T-40

using System.IO.Compression;
using System.Text;
using Nova.Core;
using Nova.Library.Services;
using Xunit;

namespace Nova.Tests;

public sealed class PackageServiceTests : IDisposable
{
    private readonly string _tempDir;

    public PackageServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "nova_pkg_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }

    [Fact]
    public void BuildAndValidatePackage_ValidManifest_ReturnsSuccess()
    {
        var pkgPath = Path.Combine(_tempDir, "valid.nova");
        var manifest = new PackageManifest
        {
            Title = "Aurora Reactive Web",
            Kind = "interactive",
            Engine = "web",
            Author = "NOVA Team",
            Version = "1.0.0",
            Entrypoint = "index.html"
        };

        var files = new Dictionary<string, byte[]>
        {
            ["index.html"] = Encoding.UTF8.GetBytes("<!DOCTYPE html><html><body><h1>NOVA</h1></body></html>"),
            ["style.css"] = Encoding.UTF8.GetBytes("body { background: #000; }")
        };

        var buildRes = PackageService.BuildPackage(pkgPath, manifest, files);
        Assert.True(buildRes.IsSuccess);
        Assert.True(File.Exists(pkgPath));

        var valRes = PackageService.ValidatePackage(pkgPath);
        Assert.True(valRes.IsSuccess);
        Assert.Equal("Aurora Reactive Web", valRes.Value.Title);
        Assert.Equal("index.html", valRes.Value.Entrypoint);
    }

    [Fact]
    public void ValidatePackage_MissingManifest_ReturnsFailure()
    {
        var pkgPath = Path.Combine(_tempDir, "nomanifest.nova");
        using (var zip = ZipFile.Open(pkgPath, ZipArchiveMode.Create))
        {
            var entry = zip.CreateEntry("index.html");
            using var stream = entry.Open();
            stream.Write(Encoding.UTF8.GetBytes("<h1>No Manifest</h1>"));
        }

        var valRes = PackageService.ValidatePackage(pkgPath);
        Assert.True(valRes.IsFailure);
        Assert.Equal(NovaErrorCode.PackageManifestInvalid, valRes.Error.Code);
    }

    [Fact]
    public void ValidatePackage_MissingEntrypointFile_ReturnsFailure()
    {
        var pkgPath = Path.Combine(_tempDir, "noentrypoint.nova");
        var manifest = new PackageManifest
        {
            Title = "Ghost Entrypoint",
            Entrypoint = "missing_main.html"
        };

        // Build with different file
        var files = new Dictionary<string, byte[]>
        {
            ["other.html"] = Encoding.UTF8.GetBytes("<h1>Wrong file</h1>")
        };

        PackageService.BuildPackage(pkgPath, manifest, files);

        var valRes = PackageService.ValidatePackage(pkgPath);
        Assert.True(valRes.IsFailure);
        Assert.Equal(NovaErrorCode.PackageManifestInvalid, valRes.Error.Code);
    }

    [Fact]
    public void ValidatePackage_DisallowedExecutable_RejectsFileType_T16()
    {
        var pkgPath = Path.Combine(_tempDir, "malicious.nova");
        var manifest = new PackageManifest
        {
            Title = "Trojan Wallpaper",
            Entrypoint = "index.html"
        };

        var files = new Dictionary<string, byte[]>
        {
            ["index.html"] = Encoding.UTF8.GetBytes("<h1>Test</h1>"),
            ["payload.exe"] = [0x4D, 0x5A, 0x90, 0x00] // .exe inside package!
        };

        PackageService.BuildPackage(pkgPath, manifest, files);

        var valRes = PackageService.ValidatePackage(pkgPath);
        Assert.True(valRes.IsFailure);
        Assert.Equal(NovaErrorCode.FileTypeRejected, valRes.Error.Code);
    }

    [Fact]
    public void ExtractPackage_ExtractsAllFilesSuccessfully()
    {
        var pkgPath = Path.Combine(_tempDir, "extract.nova");
        var manifest = new PackageManifest
        {
            Title = "Extract Test",
            Entrypoint = "app.html"
        };

        var files = new Dictionary<string, byte[]>
        {
            ["app.html"] = Encoding.UTF8.GetBytes("<h1>App</h1>"),
            ["app.js"] = Encoding.UTF8.GetBytes("console.log('App');")
        };

        PackageService.BuildPackage(pkgPath, manifest, files);

        var extractDir = Path.Combine(_tempDir, "extracted");
        var extRes = PackageService.ExtractPackage(pkgPath, extractDir);

        Assert.True(extRes.IsSuccess);
        Assert.True(File.Exists(Path.Combine(extractDir, "manifest.json")));
        Assert.True(File.Exists(Path.Combine(extractDir, "app.html")));
        Assert.True(File.Exists(Path.Combine(extractDir, "app.js")));
    }
}
