// Nova.Tests – DownloadManager Unit & Integration Tests
// Blueprint: Section 12 – Embedded browser and download manager, T-11 to T-14

using Nova.Core.Models;
using Nova.Library.Database;
using Nova.Library.Services;
using Xunit;

namespace Nova.Tests;

public sealed class DownloadManagerTests : IDisposable
{
    private readonly string _tempDir;
    private readonly DatabaseManager _dbManager;
    private readonly WallpaperRepository _repository;
    private readonly LibraryService _libraryService;
    private readonly DownloadManager _downloadManager;

    public DownloadManagerTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "nova_dl_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);

        var dbPath = Path.Combine(_tempDir, "test.db");
        _dbManager = new DatabaseManager(dbPath);
        _dbManager.Initialize();

        _repository = new WallpaperRepository(_dbManager);
        _libraryService = new LibraryService(_dbManager, _repository, Path.Combine(_tempDir, "Library"));
        _downloadManager = new DownloadManager(_dbManager, _libraryService, Path.Combine(_tempDir, "Downloads"));
    }

    public void Dispose()
    {
        _dbManager.Dispose();
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }

    [Fact]
    public void RegisterDownload_InsertsRowInDatabase()
    {
        var item = _downloadManager.RegisterDownload(
            url: "https://example.com/wallpaper.png",
            pageUrl: "https://example.com/page",
            fileName: "wallpaper.png",
            stagingPath: Path.Combine(_tempDir, "wallpaper.png"),
            totalBytes: 1048576
        );

        Assert.True(item.Id > 0);
        Assert.Equal("wallpaper.png", item.FileName);
        Assert.Equal("downloading", item.State);
        Assert.Equal(0, item.BytesReceived);
        Assert.Equal(1048576, item.TotalBytes);

        var all = _downloadManager.GetAllDownloads();
        Assert.Contains(all, d => d.Uid == item.Uid);
    }

    [Fact]
    public void UpdateProgress_UpdatesBytesReceivedAndPercentage()
    {
        var item = _downloadManager.RegisterDownload(
            url: "https://example.com/test.png",
            pageUrl: null,
            fileName: "test.png",
            stagingPath: Path.Combine(_tempDir, "test.png"),
            totalBytes: 1000
        );

        _downloadManager.UpdateProgress(item.Uid, 500, 1000);

        var all = _downloadManager.GetAllDownloads();
        var updated = all.First(d => d.Uid == item.Uid);
        Assert.Equal(500, updated.BytesReceived);
        Assert.Equal(50.0, updated.ProgressPercentage);
    }

    [Fact]
    public async Task CompleteDownload_UpdatesState_AndImportsToLibrary()
    {
        var stagingPath = Path.Combine(_tempDir, "complete_sample.png");
        byte[] pngBytes = [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
            0x00, 0x00, 0x00, 0x0D,
            0x49, 0x48, 0x44, 0x52,
            0x00, 0x00, 0x00, 0x20,
            0x00, 0x00, 0x00, 0x20,
            0x08, 0x02, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00
        ];
        File.WriteAllBytes(stagingPath, pngBytes);

        var item = _downloadManager.RegisterDownload(
            url: "https://example.com/complete_sample.png",
            pageUrl: "https://example.com/gallery",
            fileName: "complete_sample.png",
            stagingPath: stagingPath,
            totalBytes: pngBytes.Length
        );

        var result = await _downloadManager.CompleteDownloadAsync(item.Uid, autoImport: true);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.NotNull(result.Value!.Wallpaper);
        Assert.Equal("complete_sample", result.Value.Wallpaper.Title);

        var all = _downloadManager.GetAllDownloads();
        var completed = all.First(d => d.Uid == item.Uid);
        Assert.Equal("completed", completed.State);
        Assert.NotNull(completed.CompletedAt);
    }

    [Fact]
    public void FailDownload_RecordsErrorMessage()
    {
        var item = _downloadManager.RegisterDownload(
            url: "https://example.com/fail.png",
            pageUrl: null,
            fileName: "fail.png",
            stagingPath: Path.Combine(_tempDir, "fail.png"),
            totalBytes: 500
        );

        _downloadManager.FailDownload(item.Uid, "Network connection timed out");

        var all = _downloadManager.GetAllDownloads();
        var failed = all.First(d => d.Uid == item.Uid);
        Assert.Equal("failed", failed.State);
        Assert.Equal("Network connection timed out", failed.ErrorMessage);
    }

    [Fact]
    public void DeleteDownload_RemovesRecordAndFile()
    {
        var stagingPath = Path.Combine(_tempDir, "delete_dl.png");
        File.WriteAllBytes(stagingPath, [0x01, 0x02, 0x03]);

        var item = _downloadManager.RegisterDownload(
            url: "https://example.com/delete_dl.png",
            pageUrl: null,
            fileName: "delete_dl.png",
            stagingPath: stagingPath,
            totalBytes: 3
        );

        Assert.True(File.Exists(stagingPath));

        _downloadManager.DeleteDownload(item.Uid, deleteFile: true);

        var all = _downloadManager.GetAllDownloads();
        Assert.DoesNotContain(all, d => d.Uid == item.Uid);
        Assert.False(File.Exists(stagingPath));
    }
}
