// Nova.Tests – Thumbnail Path Resolution & Safety Tests
// Verifies that path resolution handles null, empty, and non-existent paths safely without throwing

using Nova.Core.Desktop;
using Nova.Core.Models;
using Xunit;

namespace Nova.Tests;

public sealed class ThumbnailSafetyTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("   ", "   ")]
    [InlineData("non_existent_file_xyz.mp4", "non_existent_file_xyz.mp4")]
    public void ResolvePath_HandlesEdgeCasesSafely(string? input, string expected)
    {
        var resolved = DesktopWallpaperService.ResolvePath(input);
        Assert.NotNull(resolved);
        if (input == null)
        {
            Assert.Equal(expected, resolved);
        }
    }

    [Fact]
    public void ResolvePath_ExistingFile_ReturnsFullPath()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"test_sample_{Guid.NewGuid():N}.jpg");
        File.WriteAllBytes(tempFile, [0xFF, 0xD8, 0xFF, 0xE0]);
        try
        {
            var resolved = DesktopWallpaperService.ResolvePath(tempFile);
            Assert.Equal(Path.GetFullPath(tempFile), Path.GetFullPath(resolved));
            Assert.True(File.Exists(resolved));
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }
}
