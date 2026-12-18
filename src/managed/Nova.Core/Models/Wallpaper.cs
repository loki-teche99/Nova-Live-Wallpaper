// Nova.Core – Wallpaper domain model
// Blueprint: Section 13.3 (SQLite schema)

namespace Nova.Core.Models;

/// <summary>Wallpaper kind / engine type.</summary>
public enum WallpaperKind
{
    Image,
    Video,
    Animated,   // GIF
    Interactive, // Web / .nova package
    Model,       // GLB / glTF
}

/// <summary>Resource class used by the power engine.</summary>
public enum ResourceClass
{
    Low,
    Medium,
    High,
}

/// <summary>How the resource class was determined.</summary>
public enum ResourceClassSource
{
    Provisional,  // computed at import from metadata
    Measured,     // updated after real playback telemetry
}

/// <summary>
/// Core wallpaper domain model.
/// Maps to the 'wallpapers' table plus joined file and source records.
/// </summary>
public sealed record Wallpaper
{
    public int Id { get; init; }
    public Guid Uid { get; init; }
    public string Title { get; set; } = string.Empty;
    public WallpaperKind Kind { get; init; }
    public string EngineId { get; init; } = string.Empty;
    public ResourceClass ResourceClass { get; set; }
    public ResourceClassSource ResourceClassSource { get; set; }
    public DateTimeOffset ImportedAt { get; init; }
    public DateTimeOffset? LastAppliedAt { get; set; }
    public DateTimeOffset? RemovedAt { get; set; }

    // Joined from wallpaper_files WHERE role = 'original'
    public WallpaperFile? PrimaryFile { get; set; }
    // Joined from wallpaper_files WHERE role = 'thumbnail'
    public WallpaperFile? ThumbnailFile { get; set; }
    // Joined from wallpaper_files WHERE role = 'poster'
    public WallpaperFile? PosterFile { get; set; }

    public WallpaperSource? Source { get; set; }

    public bool IsFavorite { get; set; }
    public bool IsRemoved => RemovedAt.HasValue;
}

/// <summary>Maps to the 'wallpaper_files' table.</summary>
public sealed record WallpaperFile
{
    public int Id { get; init; }
    public int WallpaperId { get; init; }
    public string Role { get; init; } = "original";
    public int? VariantOf { get; init; }
    public string RelPath { get; init; } = string.Empty;
    public string Sha256 { get; init; } = string.Empty;
    public long SizeBytes { get; init; }
    public DateTimeOffset? MtimeUtc { get; init; }
    public string? Mime { get; init; }
    public int? Width { get; init; }
    public int? Height { get; init; }
    public int? FpsNum { get; init; }
    public int? FpsDen { get; init; }
    public int? DurationMs { get; init; }
    public string? Codec { get; init; }
    public bool? HasAudio { get; init; }
    public int? Bitrate { get; init; }
    public string? AnalysisJson { get; init; }
    public string Status { get; set; } = "present";

    /// <summary>Computed display FPS from rational fraction.</summary>
    public double? FpsDisplay =>
        FpsNum.HasValue && FpsDen.HasValue && FpsDen.Value > 0
            ? (double)FpsNum.Value / FpsDen.Value
            : null;
}

/// <summary>Maps to the 'wallpaper_sources' table.</summary>
public sealed record WallpaperSource
{
    public int WallpaperId { get; init; }
    public string AcquiredVia { get; init; } = "manual_import";
    public string? FileUrl { get; init; }
    public string? PageUrl { get; init; }
    public string? SiteDomain { get; init; }
    public string? Creator { get; init; }
    public string? CreatorUrl { get; init; }
    public string? LicenceName { get; init; }
    public string? LicenceUrl { get; init; }
    public string? AttributionText { get; init; }
    public string LicenceStatus { get; init; } = "unknown";
}

/// <summary>Maps to the 'downloads' table.</summary>
public sealed record DownloadRecord
{
    public int Id { get; init; }
    public Guid Uid { get; init; }
    public string Url { get; init; } = string.Empty;
    public string? PageUrl { get; init; }
    public string FileName { get; init; } = string.Empty;
    public string? StagingPath { get; init; }
    public string State { get; set; } = "detected";
    public long BytesReceived { get; set; }
    public long? TotalBytes { get; set; }
    public string? Mime { get; set; }
    public string? Sha256 { get; set; }
    public string? InterruptReason { get; set; }
    public string? ErrorCode { get; set; }
    public DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset? CompletedAt { get; set; }
    public bool IsUnread { get; set; } = true;
    public int? WebsiteId { get; init; }
    public int? WallpaperId { get; set; }
}
