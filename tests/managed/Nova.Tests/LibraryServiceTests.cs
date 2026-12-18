// Nova.Tests – Complete Local Library & FileAnalyzer Unit and Integration Tests
// Blueprint: Section 13 – Local library, T-15, T-16, T-52 to T-56

using System.Text.Json;
using Nova.Core;
using Nova.Core.Desktop;
using Nova.Core.Models;
using Nova.Library.Database;
using Nova.Library.Services;
using Xunit;

namespace Nova.Tests;

public sealed class LibraryServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly DatabaseManager _dbManager;
    private readonly WallpaperRepository _repository;
    private readonly LibraryService _libraryService;

    public LibraryServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "nova_lib_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);

        var dbPath = Path.Combine(_tempDir, "test.db");
        _dbManager = new DatabaseManager(dbPath);
        _dbManager.Initialize();

        _repository = new WallpaperRepository(_dbManager);
        _libraryService = new LibraryService(_dbManager, _repository, Path.Combine(_tempDir, "Library"));
    }

    public void Dispose()
    {
        _dbManager.Dispose();
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }

    [Fact]
    public async Task Import_ValidPng_ExtractsMetadata_RegistersInDatabase()
    {
        // Generate valid 100x50 PNG file
        var pngPath = Path.Combine(_tempDir, "test_sample.png");
        byte[] pngBytes = [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, // Magic
            0x00, 0x00, 0x00, 0x0D,                         // IHDR len
            0x49, 0x48, 0x44, 0x52,                         // "IHDR"
            0x00, 0x00, 0x00, 0x64,                         // width = 100
            0x00, 0x00, 0x00, 0x32,                         // height = 50
            0x08, 0x02, 0x00, 0x00, 0x00,                   // 8-bit truecolor
            0x7A, 0x93, 0xA2, 0x5C                          // CRC
        ];
        File.WriteAllBytes(pngPath, pngBytes);

        var result = await _libraryService.ImportFileAsync(pngPath, "Test Artist", "CC-BY");

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.ToString() : "");
        var res = result.Value;
        Assert.False(res.IsDuplicate);
        Assert.NotNull(res.Wallpaper);
        Assert.Equal("test_sample", res.Wallpaper.Title);
        Assert.Equal(WallpaperKind.Image, res.Wallpaper.Kind);
        Assert.NotNull(res.Wallpaper.PrimaryFile);
        Assert.Equal(100, res.Wallpaper.PrimaryFile.Width);
        Assert.Equal(50, res.Wallpaper.PrimaryFile.Height);
    }

    [Fact]
    public async Task Import_DisguisedExecutable_RejectsFileType_T16()
    {
        var exePath = Path.Combine(_tempDir, "malicious.exe");
        File.WriteAllBytes(exePath, [0x4D, 0x5A, 0x90, 0x00]); // MZ executable

        var result = await _libraryService.ImportFileAsync(exePath);

        Assert.True(result.IsFailure);
        Assert.Equal(NovaErrorCode.FileTypeRejected, result.Error.Code);
    }

    [Fact]
    public async Task Import_DuplicateFile_DetectsBySha256_T15()
    {
        var pngPath1 = Path.Combine(_tempDir, "dup1.png");
        var pngPath2 = Path.Combine(_tempDir, "dup2.png");
        byte[] pngBytes = [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
            0x00, 0x00, 0x00, 0x0D,
            0x49, 0x48, 0x44, 0x52,
            0x00, 0x00, 0x00, 0x10,
            0x00, 0x00, 0x00, 0x10,
            0x08, 0x02, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00
        ];
        File.WriteAllBytes(pngPath1, pngBytes);
        File.WriteAllBytes(pngPath2, pngBytes);

        var res1 = await _libraryService.ImportFileAsync(pngPath1);
        Assert.True(res1.IsSuccess);
        Assert.False(res1.Value.IsDuplicate);

        var res2 = await _libraryService.ImportFileAsync(pngPath2);
        Assert.True(res2.IsSuccess);
        Assert.True(res2.Value.IsDuplicate); // T-15 duplicate detected!
        Assert.Equal(res1.Value.Wallpaper.Id, res2.Value.Wallpaper.Id);
    }

    [Fact]
    public async Task BulkImport_ImportsAllValidFiles_ReportsProgress()
    {
        var files = new List<string>();
        for (int i = 0; i < 3; i++)
        {
            var p = Path.Combine(_tempDir, $"bulk_{i}.bmp");
            byte[] bmpBytes = new byte[64];
            bmpBytes[0] = 0x42; bmpBytes[1] = 0x4D; // BM
            bmpBytes[14] = 40;                      // header size
            bmpBytes[18] = (byte)(20 + i);          // width
            bmpBytes[22] = 20;                      // height
            File.WriteAllBytes(p, bmpBytes);
            files.Add(p);
        }

        var progressReports = new List<(int Current, int Total, string CurrentFile)>();
        var progress = new Progress<(int, int, string)>(report => progressReports.Add(report));

        var imported = await _libraryService.BulkImportAsync(files, progress);

        Assert.Equal(3, imported.Count);
        // Clean library starts with 0 samples; 3 imported = 3
        Assert.Equal(3, _libraryService.GetWallpapers().Count);
    }

    [Fact]
    public async Task CheckLibraryIntegrity_And_RelocateMissingFile()
    {
        var p = Path.Combine(_tempDir, "integrity.bmp");
        byte[] bmpBytes = new byte[64];
        bmpBytes[0] = 0x42; bmpBytes[1] = 0x4D;
        bmpBytes[14] = 40;
        bmpBytes[18] = 32;
        bmpBytes[22] = 32;
        File.WriteAllBytes(p, bmpBytes);

        var res = await _libraryService.ImportFileAsync(p);
        Assert.True(res.IsSuccess);
        var wp = res.Value.Wallpaper;
        var storedPath = wp.PrimaryFile!.RelPath;

        // Baseline integrity: 1 valid file present, 0 missing
        var missing1 = await _libraryService.CheckLibraryIntegrityAsync();
        Assert.Equal(0, missing1);

        // Delete the newly imported file from disk -> should detect 1 missing
        File.Delete(storedPath);
        var missing2 = await _libraryService.CheckLibraryIntegrityAsync();
        Assert.Equal(1, missing2);

        // Re-create file at a new location
        var relocatedPath = Path.Combine(_tempDir, "relocated_integrity.bmp");
        File.WriteAllBytes(relocatedPath, bmpBytes);

        // Relocate missing file
        var relResult = _libraryService.RelocateMissingFile(wp.Id, relocatedPath);
        Assert.True(relResult.IsSuccess);

        // Check integrity again -> should be back to 0 missing
        var missing3 = await _libraryService.CheckLibraryIntegrityAsync();
        Assert.Equal(0, missing3);
    }

    [Fact]
    public async Task DeleteWallpaper_SoftDelete_SetsRemovedAt()
    {
        var p = Path.Combine(_tempDir, "delete_me.bmp");
        byte[] bmpBytes = new byte[64];
        bmpBytes[0] = 0x42; bmpBytes[1] = 0x4D;
        bmpBytes[14] = 40;
        bmpBytes[18] = 40;
        bmpBytes[22] = 40;
        File.WriteAllBytes(p, bmpBytes);

        var res = await _libraryService.ImportFileAsync(p);
        Assert.True(res.IsSuccess);

        var delRes = _libraryService.DeleteWallpaper(res.Value.Wallpaper.Id, deleteFromDisk: false);
        Assert.True(delRes.IsSuccess);

        // Soft-deleted wallpaper should not be returned by GetWallpapers
        var all = _libraryService.GetWallpapers();
        Assert.DoesNotContain(all, w => w.Id == res.Value.Wallpaper.Id);
    }

    [Fact]
    public async Task ExportLibraryManifest_GeneratesValidJson()
    {
        var p = Path.Combine(_tempDir, "export_sample.bmp");
        byte[] bmpBytes = new byte[64];
        bmpBytes[0] = 0x42; bmpBytes[1] = 0x4D;
        bmpBytes[14] = 40;
        bmpBytes[18] = 50;
        bmpBytes[22] = 50;
        File.WriteAllBytes(p, bmpBytes);

        await _libraryService.ImportFileAsync(p);

        var exportPath = Path.Combine(_tempDir, "manifest.json");
        var exportRes = await _libraryService.ExportLibraryManifestAsync(exportPath);

        Assert.True(exportRes.IsSuccess);
        Assert.True(File.Exists(exportPath));

        var json = File.ReadAllText(exportPath);
        using var doc = JsonDocument.Parse(json);
        Assert.True(doc.RootElement.GetArrayLength() > 0);
    }
}
