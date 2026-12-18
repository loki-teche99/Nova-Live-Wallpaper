// Nova.Core – IPC contract types (C# side)
// Blueprint: Section 14 – IPC contract specification

namespace Nova.Contracts;

// ── Envelope ───────────────────────────────────────────────────────────────

/// <summary>
/// Every IPC message is wrapped in this envelope.
/// Blueprint: Section 14 – Framing: 4-byte length + UTF-8 JSON.
/// </summary>
public sealed record MessageEnvelope
{
    public int Version { get; init; } = 1;
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string? ReplyTo { get; init; }
    public string Type { get; init; } = string.Empty;
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;
    public object? Body { get; init; }
}

// ── App → Agent messages ───────────────────────────────────────────────────

public sealed record SetWallpaperMessage(
    Guid WallpaperUid,
    IReadOnlyList<string> MonitorKeys,
    string Mode)      // "single" | "duplicate" | "span"
{
    public const string Type = "SetWallpaper";
}

public sealed record StopWallpaperMessage(IReadOnlyList<string> MonitorKeys)
{
    public const string Type = "StopWallpaper";
}

public sealed record ManualPauseMessage(bool Paused)
{
    public const string Type = "ManualPause";
}

public sealed record GetStatusMessage
{
    public const string Type = "GetStatus";
}

public sealed record SubscribeEventsMessage
{
    public const string Type = "SubscribeEvents";
}

public sealed record ApplySettingsMessage(string SettingsJson)
{
    public const string Type = "ApplySettings";
}

// ── Agent → App messages ───────────────────────────────────────────────────

public sealed record SessionStateChangedMessage(
    string MonitorKey,
    string State,            // "Starting"|"Running"|"Paused"|"Throttled"|"Recovering"|"Failed"|"Stopped"
    string? WallpaperUid,
    string? ErrorCode)
{
    public const string Type = "SessionStateChanged";
}

public sealed record ProfileChangedMessage(
    string MonitorKey,
    string Profile,
    IReadOnlyList<string> Reasons)
{
    public const string Type = "ProfileChanged";
}

public sealed record MetricsMessage(
    string MonitorKey,
    double? CpuPct,
    double? Gpu3dPct,
    double? GpuDecodePct,
    double? WorkingSetMb,
    double? FpsAvg,
    double? FrameTimeP95Ms)
{
    public const string Type = "Metrics";
}

public sealed record ErrorMessage(
    string Code,
    string UserMessage,
    string? MonitorKey = null)
{
    public const string Type = "Error";
}

// ── Agent → Renderer messages ──────────────────────────────────────────────

public sealed record LoadMessage(
    string SessionId,
    string FilePath,
    string EngineId,
    string EngineParamsJson,
    RenderBudgetDto Budget)
{
    public const string Type = "Load";
}

public sealed record SetBudgetMessage(int Epoch, RenderBudgetDto Budget)
{
    public const string Type = "SetBudget";
}

public sealed record PauseMessage
{
    public const string Type = "Pause";
}

public sealed record ResumeMessage
{
    public const string Type = "Resume";
}

public sealed record ReattachMessage(string MonitorKey)
{
    public const string Type = "Reattach";
}

public sealed record ShutdownMessage
{
    public const string Type = "Shutdown";
}

// ── Renderer → Agent messages ──────────────────────────────────────────────

public sealed record HelloMessage(
    int MinContractVersion,
    int MaxContractVersion,
    IReadOnlyList<string> Capabilities)
{
    public const string Type = "Hello";
}

public sealed record ShellAttachResultMessage(bool Success, string? FailureReason)
{
    public const string Type = "ShellAttachResult";
}

public sealed record FirstFrameMessage(string SessionId)
{
    public const string Type = "FirstFrame";
}

public sealed record HeartbeatMessage(string SessionId, DateTimeOffset Timestamp)
{
    public const string Type = "Heartbeat";
}

public sealed record TelemetryMessage(
    string SessionId,
    double? CpuMs,
    double? GpuMs,
    double? FpsAvg,
    double? FrameTimeP95Ms)
{
    public const string Type = "Telemetry";
}

// ── Shared DTOs ────────────────────────────────────────────────────────────

public sealed record RenderBudgetDto(
    int Epoch,
    int FpsCap,
    double Scale,
    bool Audio,
    bool Paused,
    IReadOnlyList<string> Reasons);

public sealed record StatusSnapshot(
    IReadOnlyList<MonitorSessionStatus> Sessions,
    string ActiveProfile,
    bool OnBattery,
    int? BatteryPct);

public sealed record MonitorSessionStatus(
    string MonitorKey,
    string? WallpaperUid,
    string State,
    string Profile);
