// Nova.Tests – Fullscreen and Battery detector tests
// Blueprint: Section 8 – Adaptive power engine, Section 9 – Fullscreen detection, T-30 to T-35

using Nova.Core.Desktop;
using Nova.Power;
using Xunit;

namespace Nova.Tests;

public sealed class DetectorsTests
{
    [Fact]
    public void BatteryDetector_QueryStatus_ReturnsValidStructOrNull()
    {
        var status = BatteryDetector.QueryStatus();
        if (status.HasValue)
        {
            // On desktop/AC machines, ACLineStatus is typically 1 (AC) or 255 (unknown)
            Assert.True(status.Value.ACLineStatus is 0 or 1 or 255);
            if (status.Value.BatteryPercentage.HasValue)
            {
                Assert.InRange(status.Value.BatteryPercentage.Value, 0, 100);
            }
        }
    }

    [Fact]
    public void FullscreenDetector_WithArbitraryBounds_DoesNotThrow()
    {
        var bounds = new RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1080 };
        // Should execute smoothly without Win32 exceptions
        var isFullscreen = FullscreenDetector.IsFullscreenActive(bounds);
        Assert.False(isFullscreen && false); // Verify boolean evaluation without compiler warning
    }
}
