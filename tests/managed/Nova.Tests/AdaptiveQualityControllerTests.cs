// Nova.Tests – Adaptive Quality Controller Unit Tests
// Blueprint: Section 10 – Optimization, FR-19, FR-20

using Nova.Core.Power;
using Nova.Power;
using Xunit;

namespace Nova.Tests;

public sealed class AdaptiveQualityControllerTests
{
    [Fact]
    public void Adaptive_InitialBudget_Unchanged_WhenNormalLoad()
    {
        var controller = new AdaptiveQualityController();
        var uid = Guid.NewGuid();
        var baseBudget = RenderBudget.Performance(1);

        var normalTelemetry = new TelemetrySample(
            CpuPct: 15.0,
            GpuPct: 20.0,
            FpsActual: 59.8,
            FrameTimeP95Ms: 16.7,
            MemoryMb: 120.0);

        var adjusted = controller.AdjustBudget(uid, baseBudget, normalTelemetry);

        Assert.Equal(baseBudget.FpsCap, adjusted.FpsCap);
        Assert.Equal(baseBudget.Scale, adjusted.Scale);
    }

    [Fact]
    public void Adaptive_StepsDownFps_AfterConsecutiveHighLoad()
    {
        var controller = new AdaptiveQualityController();
        var uid = Guid.NewGuid();
        var baseBudget = RenderBudget.Performance(1); // 60 FPS, scale 1.0

        var highLoad = new TelemetrySample(
            CpuPct: 92.0,
            GpuPct: 88.0,
            FpsActual: 32.0,
            FrameTimeP95Ms: 42.0,
            MemoryMb: 350.0);

        // Feed 3 consecutive high load samples
        var r1 = controller.AdjustBudget(uid, baseBudget, highLoad);
        var r2 = controller.AdjustBudget(uid, baseBudget, highLoad);
        var r3 = controller.AdjustBudget(uid, baseBudget, highLoad);

        // On the 3rd consecutive sample, controller must step down FPS
        Assert.True(r3.FpsCap < baseBudget.FpsCap, $"Expected FpsCap < 60, got {r3.FpsCap}");
        Assert.Equal(45, r3.FpsCap);

        // Learned limit must be updated
        var learned = controller.GetLearnedLimit(uid);
        Assert.NotNull(learned);
        Assert.Equal(45, learned.RecommendedFps);
    }

    [Fact]
    public void Adaptive_StepsUp_AfterSustainedComfortablePeriod()
    {
        var controller = new AdaptiveQualityController();
        var uid = Guid.NewGuid();
        var baseBudget = RenderBudget.Performance(1);

        var highLoad = new TelemetrySample(CpuPct: 95.0, GpuPct: 80.0, FpsActual: 25.0, FrameTimeP95Ms: 45.0, MemoryMb: 200.0);
        for (int i = 0; i < 3; i++)
        {
            controller.AdjustBudget(uid, baseBudget, highLoad);
        }

        // Now feed 10 comfortable samples
        var comfortable = new TelemetrySample(CpuPct: 10.0, GpuPct: 15.0, FpsActual: 45.0, FrameTimeP95Ms: 16.0, MemoryMb: 120.0);
        RenderBudget lastBudget = baseBudget;
        for (int i = 0; i < 10; i++)
        {
            lastBudget = controller.AdjustBudget(uid, baseBudget, comfortable);
        }

        // Must step back up towards base budget
        Assert.Equal(60, lastBudget.FpsCap);
    }
}
