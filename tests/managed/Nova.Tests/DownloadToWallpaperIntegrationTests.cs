// Nova.Tests – Downloaded Video to Wallpaper End-to-End Integration Test
// Blueprint & Gap-Closure Audit: Task 4 (Steps 1 through 14)

using System.Diagnostics;
using System.Security.Cryptography;
using Nova.Core.Models;
using Nova.Library.Database;
using Nova.Library.Services;
using Xunit;

namespace Nova.Tests;

public sealed class DownloadToWallpaperIntegrationTests : IDisposable
{
    private readonly string _testRoot;
    private readonly string _dbPath;
    private readonly string _downloadsDir;
    private readonly string _libraryDir;
    private readonly string _sampleVideoSource;

    public DownloadToWallpaperIntegrationTests()
    {
        _testRoot = Path.Combine(Path.GetTempPath(), "nova_dl2wp_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_testRoot);

        _dbPath = Path.Combine(_testRoot, "nova.db");
        _downloadsDir = Path.Combine(_testRoot, "Downloads");
        _libraryDir = Path.Combine(_testRoot, "Library");

        Directory.CreateDirectory(_downloadsDir);
        Directory.CreateDirectory(_libraryDir);

        _sampleVideoSource = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, @"..\..\..\..\..\samples\cyberpunk-city\city.mp4"));
        if (!File.Exists(_sampleVideoSource))
        {
            // Fallback candidate path
            _sampleVideoSource = @"C:\Users\lokes\Documents\Walli Live\samples\cyberpunk-city\city.mp4";
        }
    }

    public void Dispose()
    {
        try { Directory.Delete(_testRoot, recursive: true); } catch { }
    }

    [Fact]
    public async Task Download_To_Library_To_Renderer_Pipeline_Succeeds()
    {
        Assert.True(File.Exists(_sampleVideoSource), $"Sample video source must exist: {_sampleVideoSource}");

        // Compute expected SHA-256 hash of the video
        string expectedSha256;
        using (var sha = SHA256.Create())
        using (var fs = File.OpenRead(_sampleVideoSource))
        {
            var hashBytes = await sha.ComputeHashAsync(fs);
            expectedSha256 = Convert.ToHexString(hashBytes).ToLowerInvariant();
        }

        // --- Step 1 to 4: Simulate WebView2 download initiation and staging ---
        var dbManager = new DatabaseManager(_dbPath);
        dbManager.Initialize();
        var repo = new WallpaperRepository(dbManager);
        var libService = new LibraryService(dbManager, repo, _libraryDir);
        var dlManager = new DownloadManager(dbManager, libService, _downloadsDir);

        var stagingDir = dlManager.GetStagingDirectory();
        Directory.CreateDirectory(stagingDir);

        var originalFileName = "cyberpunk_city_1080p.mp4";
        var stagingFilePath = Path.Combine(stagingDir, originalFileName);

        // Atomic reservation verification:
        using (var placeholder = new FileStream(stagingFilePath, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite))
        {
            // Atomically reserved
        }

        // Copy source video into reserved staging file
        File.Copy(_sampleVideoSource, stagingFilePath, overwrite: true);

        // --- Step 5 & 6: File completion & integrity confirmed ---
        var stagingFileInfo = new FileInfo(stagingFilePath);
        Assert.True(stagingFileInfo.Exists);
        Assert.True(stagingFileInfo.Length > 0);

        // Verify magic bytes (ftyp)
        var header = new byte[8];
        using (var stream = File.OpenRead(stagingFilePath))
        {
            await stream.ReadExactlyAsync(header, 0, 8);
        }
        var ftypString = System.Text.Encoding.ASCII.GetString(header, 4, 4);
        Assert.Equal("ftyp", ftypString);

        // --- Step 7: Download database record written ---
        var downloadItem = dlManager.RegisterDownload(
            url: "https://www.pexels.com/video/cyberpunk-city-847291/",
            pageUrl: "https://www.pexels.com/search/videos/wallpaper/",
            fileName: originalFileName,
            stagingPath: stagingFilePath,
            totalBytes: stagingFileInfo.Length
        );

        Assert.True(downloadItem.Id > 0);
        Assert.Equal("downloading", downloadItem.State);

        // --- Step 8: Update progress to 100% and complete download ---
        dlManager.UpdateProgress(downloadItem.Uid, stagingFileInfo.Length, stagingFileInfo.Length);
        var completeResult = await dlManager.CompleteDownloadAsync(downloadItem.Uid, autoImport: true);
        Assert.True(completeResult.IsSuccess);

        // --- Step 9: Simulate App Restart — Data survives restart ---
        dbManager.Dispose();
        var restartedDb = new DatabaseManager(_dbPath);
        restartedDb.Initialize();
        var restartedRepo = new WallpaperRepository(restartedDb);
        var restartedLib = new LibraryService(restartedDb, restartedRepo, _libraryDir);
        var restartedDl = new DownloadManager(restartedDb, restartedLib, _downloadsDir);

        var downloadsAfterRestart = restartedDl.GetAllDownloads();
        var persistedItem = downloadsAfterRestart.FirstOrDefault(d => d.Uid == downloadItem.Uid);
        Assert.NotNull(persistedItem);
        Assert.Equal("completed", persistedItem.State);
        Assert.Equal(stagingFileInfo.Length, persistedItem.BytesReceived);

        // --- Step 10 & 11: Import copies exact file into library with matching SHA-256 hash ---
        var wallpapers = restartedRepo.GetAll();
        var importedWp = wallpapers.FirstOrDefault(w => w.Title == Path.GetFileNameWithoutExtension(originalFileName));
        Assert.NotNull(importedWp);
        Assert.NotNull(importedWp.PrimaryFile);
        Assert.Equal(expectedSha256, importedWp.PrimaryFile.Sha256);

        var mediaPath = Path.Combine(_libraryDir, importedWp.PrimaryFile.RelPath);
        Assert.True(File.Exists(mediaPath), $"Imported file must exist at: {mediaPath}");

        // --- Step 12 & 13: Exact media path passed to renderer for isolated execution ---
        var rendererExe = @"C:\Users\lokes\Documents\Walli Live\build\native\Release\nova-renderer.exe";

        if (File.Exists(rendererExe))
        {
            var psi = new ProcessStartInfo
            {
                FileName = rendererExe,
                Arguments = $"--wallpaper \"{mediaPath}\" --kind video --windowed --frames 30",
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var rendererProc = Process.Start(psi);
            Assert.NotNull(rendererProc);

            var exited = rendererProc.WaitForExit(15000);
            Assert.True(exited, "Renderer process should exit cleanly within 15 seconds.");
            Assert.Equal(0, rendererProc.ExitCode);
        }

        restartedDb.Dispose();
    }

    [Fact]
    public void Failed_And_Cancelled_Downloads_Are_Recorded_Accurately()
    {
        using var db = new DatabaseManager(_dbPath);
        db.Initialize();
        var repo = new WallpaperRepository(db);
        var lib = new LibraryService(db, repo, _libraryDir);
        var dlMgr = new DownloadManager(db, lib, _downloadsDir);

        // 1. Test Failed Download
        var failedItem = dlMgr.RegisterDownload(
            url: "https://example.com/bad_video.mp4",
            pageUrl: "https://example.com",
            fileName: "bad_video.mp4",
            stagingPath: Path.Combine(_downloadsDir, "bad_video.mp4"),
            totalBytes: 1000
        );

        dlMgr.FailDownload(failedItem.Uid, "Network connection lost");
        var allDownloads = dlMgr.GetAllDownloads();
        var failedRecord = allDownloads.FirstOrDefault(d => d.Uid == failedItem.Uid);
        Assert.NotNull(failedRecord);
        Assert.Equal("failed", failedRecord.State);
        Assert.Equal("Network connection lost", failedRecord.ErrorMessage);

        // 2. Test Cancelled Download
        var cancelledItem = dlMgr.RegisterDownload(
            url: "https://example.com/cancelled_video.mp4",
            pageUrl: "https://example.com",
            fileName: "cancelled_video.mp4",
            stagingPath: Path.Combine(_downloadsDir, "cancelled_video.mp4"),
            totalBytes: 5000
        );

        dlMgr.CancelDownload(cancelledItem.Uid);
        var cancelledRecord = dlMgr.GetAllDownloads().FirstOrDefault(d => d.Uid == cancelledItem.Uid);
        Assert.NotNull(cancelledRecord);
        Assert.Equal("cancelled", cancelledRecord.State);
    }
}
