// Nova.Tests – Static Wallpaper End-to-End Workflow Tests
// Blueprint: Section 6.1, Section 13 – Local library, T-01 to T-04, T-15, T-16

using Nova.Core;
using Nova.Core.Desktop;
using Nova.Library.Database;
using Nova.Library.Services;
using Xunit;

namespace Nova.Tests;

public sealed class StaticWallpaperWorkflowTests : IDisposable
{
    private readonly string _tempDbPath;
    private readonly string _tempDir;
    private readonly DatabaseManager _dbManager;
    private readonly WallpaperRepository _repository;
    private readonly StaticWallpaperWorkflowService _workflowService;

    public StaticWallpaperWorkflowTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"nova_workflow_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _tempDbPath = Path.Combine(_tempDir, "test.db");

        _dbManager = new DatabaseManager(_tempDbPath);
        _dbManager.Initialize();
        _repository = new WallpaperRepository(_dbManager);
        _workflowService = new StaticWallpaperWorkflowService(_dbManager, _repository, new DesktopWallpaperService());
    }

    public void Dispose()
    {
        _dbManager.Dispose();
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, true);
            }
        }
        catch { }
    }

    private string CreateTestImage(string filename, byte[] header)
    {
        var path = Path.Combine(_tempDir, filename);
        using var fs = File.Create(path);
        fs.Write(header);
        // Write 64 bytes of dummy payload
        var payload = new byte[64];
        new Random(42).NextBytes(payload);
        fs.Write(payload);
        return path;
    }

    [Fact]
    public void ValidateImageSignature_ValidFormats_Pass()
    {
        var pngPath = CreateTestImage("test.png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var resPng = StaticWallpaperWorkflowService.ValidateImageSignature(pngPath);
        Assert.True(resPng.IsSuccess);
        Assert.Equal("image/png", resPng.Value);

        var jpgPath = CreateTestImage("test.jpg", [0xFF, 0xD8, 0xFF, 0xE0]);
        var resJpg = StaticWallpaperWorkflowService.ValidateImageSignature(jpgPath);
        Assert.True(resJpg.IsSuccess);
        Assert.Equal("image/jpeg", resJpg.Value);

        var bmpPath = CreateTestImage("test.bmp", [0x42, 0x4D, 0x00, 0x00]);
        var resBmp = StaticWallpaperWorkflowService.ValidateImageSignature(bmpPath);
        Assert.True(resBmp.IsSuccess);
        Assert.Equal("image/bmp", resBmp.Value);
    }

    [Fact]
    public void ValidateImageSignature_DisguisedExecutable_Rejected_T16()
    {
        // MZ header disguised with .png extension
        var fakeExePath = CreateTestImage("malicious.png", [0x4D, 0x5A, 0x90, 0x00]);
        var result = StaticWallpaperWorkflowService.ValidateImageSignature(fakeExePath);

        Assert.True(result.IsFailure);
        Assert.Equal(NovaErrorCode.FileTypeRejected, result.Error.Code);
    }

    [Fact]
    public void ImportImage_EndToEnd_RegistersInDatabase()
    {
        var validPng = CreateTestImage("valid_sample.png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var importRes = _workflowService.ImportImage(validPng, creator: "TestArtist", licence: "CC0");

        Assert.True(importRes.IsSuccess);
        Assert.False(importRes.Value.IsDuplicate);
        Assert.NotNull(importRes.Value.Wallpaper);
        Assert.Equal("valid_sample", importRes.Value.Wallpaper.Title);
        Assert.Equal("TestArtist", importRes.Value.Wallpaper.Source?.Creator);
        Assert.NotEmpty(importRes.Value.Sha256);
    }

    [Fact]
    public void ImportImage_DuplicateDetected_ReturnsExisting_T15()
    {
        var testPng = CreateTestImage("first_import.png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var first = _workflowService.ImportImage(testPng);
        Assert.True(first.IsSuccess);
        Assert.False(first.Value.IsDuplicate);

        // Import second file with identical content
        var copyPng = Path.Combine(_tempDir, "second_import.png");
        File.Copy(testPng, copyPng);

        var second = _workflowService.ImportImage(copyPng);
        Assert.True(second.IsSuccess);
        Assert.True(second.Value.IsDuplicate);
        Assert.Equal(first.Value.Wallpaper.Id, second.Value.Wallpaper.Id);
    }

    [Fact]
    public void ApplyWallpaper_UpdatesStateAndAssignment_WithoutTouchingDesktop()
    {
        var testPng = CreateTestImage("desktop_target.png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var importRes = _workflowService.ImportImage(testPng);
        Assert.True(importRes.IsSuccess);

        var wpId = importRes.Value.Wallpaper.Id;
        const string monitorKey = @"\\.\DISPLAY1";

        // Apply with applyToShell = false (isolated test mode)
        var applyResult = _workflowService.ApplyWallpaper(wpId, monitorKey, applyToShell: false);
        Assert.True(applyResult.IsSuccess);

        var currentlyApplied = _repository.GetCurrentlyApplied(monitorKey);
        Assert.NotNull(currentlyApplied);
        Assert.Equal(wpId, currentlyApplied.Id);
        Assert.NotNull(currentlyApplied.LastAppliedAt);
    }
}
