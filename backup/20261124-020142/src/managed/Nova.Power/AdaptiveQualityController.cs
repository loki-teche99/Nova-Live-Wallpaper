// Nova.Power – Adaptive Quality Controller
// Blueprint: Section 10 – GPU and resource optimization architecture, FR-19, FR-20

using Nova.Core.Power;
using System.Collections.Concurrent;

namespace Nova.Power;

public sealed record TelemetrySample(
    double CpuPct,
    double GpuPct,
    double FpsActual,
    double FrameTimeP95Ms,
    double MemoryMb);

public sealed record LearnedQualityLimit(
    Guid WallpaperUid,
    int RecommendedFps,
    double RecommendedScale,
    int SamplesAnalyzed);

public sealed class AdaptiveQualityController
{
    private const double HighCpuThresholdPct = 80.0;
    private const double HighFrameTimeThresholdMs = 35.0; // target ~30fps min
    private const int ConsecutiveSamplesForStepDown = 3;
    private const int ConsecutiveSamplesForStepUp = 10;

    private readonly ConcurrentDictionary<Guid, LearnedQualityLimit> _learnedLimits = new();
    private readonly ConcurrentDictionary<Guid, QualityState> _states = new();

    private sealed class QualityState
    {
        public int ConsecutiveStalls;
        public int ConsecutiveComfortable;
        public int CurrentFpsCap = 60;
        public double CurrentScale = 1.0;
    }

    public RenderBudget AdjustBudget(
        Guid wallpaperUid,
        RenderBudget baseBudget,
        TelemetrySample telemetry)
    {
        if (baseBudget.Paused || baseBudget.FpsCap <= 0)
        {
            return baseBudget;
        }

        var state = _states.GetOrAdd(wallpaperUid, _ => new QualityState
        {
            CurrentFpsCap = baseBudget.FpsCap,
            CurrentScale = baseBudget.Scale
        });

        bool isStruggling = telemetry.CpuPct > HighCpuThresholdPct ||
                            (telemetry.FrameTimeP95Ms > HighFrameTimeThresholdMs && telemetry.FpsActual < state.CurrentFpsCap * 0.7);

        if (isStruggling)
        {
            state.ConsecutiveStalls++;
            state.ConsecutiveComfortable = 0;

            if (state.ConsecutiveStalls >= ConsecutiveSamplesForStepDown)
            {
                // Step down quality
                state.CurrentFpsCap = StepDownFps(state.CurrentFpsCap);
                if (state.CurrentFpsCap <= 30)
                {
                    state.CurrentScale = Math.Max(0.5, state.CurrentScale - 0.25);
                }
                state.ConsecutiveStalls = 0;

                // Update learned limit
                UpdateLearnedLimit(wallpaperUid, state.CurrentFpsCap, state.CurrentScale);
            }
        }
        else
        {
            state.ConsecutiveComfortable++;
            state.ConsecutiveStalls = 0;

            if (state.ConsecutiveComfortable >= ConsecutiveSamplesForStepUp)
            {
                // Step up quality with hysteresis, bounded by baseBudget
                state.CurrentFpsCap = Math.Min(baseBudget.FpsCap, StepUpFps(state.CurrentFpsCap));
                state.CurrentScale = Math.Min(baseBudget.Scale, state.CurrentScale + 0.25);
                state.ConsecutiveComfortable = 0;
            }
        }

        // Return adaptive budget
        var effectiveFps = Math.Min(baseBudget.FpsCap, state.CurrentFpsCap);
        var effectiveScale = Math.Min(baseBudget.Scale, state.CurrentScale);

        var reasons = new List<string>(baseBudget.Reasons);
        if (effectiveFps < baseBudget.FpsCap || effectiveScale < baseBudget.Scale)
        {
            reasons.Add($"adaptive_throttled_{effectiveFps}fps_{(int)(effectiveScale * 100)}pct");
        }

        return new RenderBudget(
            baseBudget.Epoch + 1,
            effectiveFps,
            effectiveScale,
            baseBudget.Audio,
            baseBudget.Paused,
            reasons);
    }

    public LearnedQualityLimit? GetLearnedLimit(Guid wallpaperUid)
    {
        return _learnedLimits.TryGetValue(wallpaperUid, out var limit) ? limit : null;
    }

    public void ResetLearning(Guid wallpaperUid)
    {
        _learnedLimits.TryRemove(wallpaperUid, out _);
        _states.TryRemove(wallpaperUid, out _);
    }

    private void UpdateLearnedLimit(Guid uid, int fps, double scale)
    {
        _learnedLimits.AddOrUpdate(
            uid,
            _ => new LearnedQualityLimit(uid, fps, scale, 1),
            (_, existing) => new LearnedQualityLimit(uid, Math.Min(existing.RecommendedFps, fps), Math.Min(existing.RecommendedScale, scale), existing.SamplesAnalyzed + 1));
    }

    private static int StepDownFps(int current) => current switch
    {
        > 45 => 45,
        > 30 => 30,
        > 20 => 20,
        > 15 => 15,
        _ => 15
    };

    private static int StepUpFps(int current) => current switch
    {
        < 20 => 20,
        < 30 => 30,
        < 45 => 45,
        _ => 60
    };
}
