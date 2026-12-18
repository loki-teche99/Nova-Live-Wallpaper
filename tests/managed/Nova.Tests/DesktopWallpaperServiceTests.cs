// Nova.Tests – Desktop Wallpaper Service Tests
// Blueprint: Section 6.1 – Static wallpapers, Tests T-01 to T-04

using Nova.Core;
using Nova.Core.Desktop;
using Xunit;

namespace Nova.Tests;

public sealed class DesktopWallpaperServiceTests
{
    private readonly DesktopWallpaperService _service = new();

    [Theory]
    [InlineData("image.jpg", true)]
    [InlineData("image.JPEG", true)]
    [InlineData("photo.png", true)]
    [InlineData("background.bmp", true)]
    [InlineData("modern.webp", true)]
    [InlineData("video.mp4", false)]
    [InlineData("archive.zip", false)]
    [InlineData("malicious.exe", false)]
    [InlineData("script.bat", false)]
    [InlineData("", false)]
    public void IsSupportedFormat_ReturnsExpected(string filename, bool expected)
    {
        var result = _service.IsSupportedFormat(filename);
        Assert.Equal(expected, result);
    }

    [Fact]
    public void SetWallpaper_NonExistentFile_ReturnsFileNotFound()
    {
        var fakePath = Path.Combine(Path.GetTempPath(), $"nonexistent_{Guid.NewGuid():N}.png");
        var result = _service.SetWallpaper(null, fakePath);

        Assert.True(result.IsFailure);
        Assert.Equal(NovaErrorCode.FileNotFound, result.Error.Code);
    }

    [Fact]
    public void SetWallpaper_UnsupportedFile_ReturnsUnsupportedFormat()
    {
        var tempFile = Path.GetTempFileName();
        try
        {
            var result = _service.SetWallpaper(null, tempFile); // .tmp extension
            Assert.True(result.IsFailure);
            Assert.Equal(NovaErrorCode.UnsupportedFormat, result.Error.Code);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void RECT_CalculatesWidthAndHeightCorrectly()
    {
        var rect = new RECT { Left = 100, Top = 50, Right = 1920, Bottom = 1080 };
        Assert.Equal(1820, rect.Width);
        Assert.Equal(1030, rect.Height);
    }

    [Fact]
    public void PositionEnum_MatchesWindowsDesktopPositions()
    {
        Assert.Equal(0, (int)DesktopWallpaperPosition.Center);
        Assert.Equal(1, (int)DesktopWallpaperPosition.Tile);
        Assert.Equal(2, (int)DesktopWallpaperPosition.Stretch);
        Assert.Equal(3, (int)DesktopWallpaperPosition.Fit);
        Assert.Equal(4, (int)DesktopWallpaperPosition.Fill);
        Assert.Equal(5, (int)DesktopWallpaperPosition.Span);
    }
}
