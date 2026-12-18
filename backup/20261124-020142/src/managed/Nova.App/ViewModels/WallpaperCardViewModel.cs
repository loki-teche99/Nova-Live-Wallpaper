// Nova.App – Wallpaper Card View Model
// Blueprint: Section 6.7 – Wallpaper card, Section 17.1 – Visual tokens

using CommunityToolkit.Mvvm.ComponentModel;
using Nova.Core.Models;

namespace Nova.App.ViewModels;

public sealed partial class WallpaperCardViewModel : ObservableObject
{
    public int Id { get; set; }
    public Guid Uid { get; set; }
    public string Title { get; set; } = string.Empty;
    public WallpaperKind Kind { get; set; }
    public string KindDisplay { get; set; } = string.Empty;
    public string EngineId { get; set; } = string.Empty;
    public string ResolutionDisplay { get; set; } = string.Empty;
    public string FpsDisplay { get; set; } = string.Empty;
    public ResourceClass ResourceClass { get; set; }
    public string ResourceClassDisplay { get; set; } = string.Empty;
    public string Creator { get; set; } = string.Empty;
    public string Licence { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string GradientStart { get; set; } = "#35D6FF";
    public string GradientEnd { get; set; } = "#8B5CF6";
    public string Tags { get; set; } = string.Empty;
    public string? LastAppliedDisplay { get; set; }
    public bool IsSampleContent { get; set; } = true;
    public string? ThumbnailPath { get; set; }
    public bool HasThumbnail => !string.IsNullOrEmpty(ThumbnailPath) && System.IO.File.Exists(ThumbnailPath);
    public Microsoft.UI.Xaml.Visibility ThumbnailVisibility =>
        HasThumbnail ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    private Microsoft.UI.Xaml.Media.ImageSource? _thumbnailImage;
    public Microsoft.UI.Xaml.Media.ImageSource? ThumbnailImage
    {
        get
        {
            if (_thumbnailImage != null) return _thumbnailImage;
            if (HasThumbnail && !string.IsNullOrEmpty(ThumbnailPath))
            {
                try
                {
                    _thumbnailImage = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(ThumbnailPath));
                }
                catch
                {
                    _thumbnailImage = null;
                }
            }
            return _thumbnailImage;
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FavoriteGlyph))]
    public partial bool IsFavorite { get; set; }

    public string FavoriteGlyph => IsFavorite ? "\uEB52" : "\uEB51";

    public static WallpaperCardViewModel FromModel(Wallpaper wp)
    {
        var rawPath = wp.PrimaryFile?.RelPath ?? string.Empty;
        var resolvedPath = Nova.Core.Desktop.DesktopWallpaperService.ResolvePath(rawPath);
        string? thumb = null;
        if (!string.IsNullOrEmpty(resolvedPath) && System.IO.File.Exists(resolvedPath))
        {
            var ext = System.IO.Path.GetExtension(resolvedPath).ToLowerInvariant();
            if (ext is ".jpg" or ".jpeg" or ".png" or ".bmp" or ".webp")
            {
                thumb = resolvedPath;
            }
        }
        var kindStr = wp.Kind switch
        {
            WallpaperKind.Video => "4K VIDEO",
            WallpaperKind.Interactive => "INTERACTIVE",
            WallpaperKind.Image => "STATIC IMAGE",
            WallpaperKind.Animated => "ANIMATED GIF",
            WallpaperKind.Model => "3D MODEL",
            _ => "WALLPAPER"
        };

        var res = wp.PrimaryFile?.Width > 0 && wp.PrimaryFile?.Height > 0
            ? $"{wp.PrimaryFile.Width} × {wp.PrimaryFile.Height}"
            : "4K UHD";

        var fps = wp.PrimaryFile?.FpsDisplay.HasValue == true
            ? $"{Math.Round(wp.PrimaryFile.FpsDisplay.Value)} FPS"
            : (wp.Kind == WallpaperKind.Image ? "STATIC" : "60 FPS");

        var rc = wp.ResourceClass switch
        {
            ResourceClass.Low => "LOW POWER",
            ResourceClass.Medium => "BALANCED",
            ResourceClass.High => "PERFORMANCE",
            _ => "NORMAL"
        };

        var (startColor, endColor) = wp.Id switch
        {
            1 => ("#00F2FE", "#4FACFE"),
            2 => ("#FF0844", "#FFB199"),
            3 => ("#654EA3", "#EAAFC8"),
            4 => ("#F857A6", "#FF5858"),
            5 => ("#0BA360", "#3CBA92"),
            6 => ("#43E97B", "#38F9D7"),
            7 => ("#FA709A", "#FEE140"),
            8 => ("#B224EF", "#7579FF"),
            9 => ("#48C6EF", "#6F86D6"),
            10 => ("#F38181", "#FCE38A"),
            _ => ("#35D6FF", "#8B5CF6")
        };

        var isSample = wp.Source?.AcquiredVia == "sample" || wp.Id <= 10;
        var tags = isSample ? (wp.Kind switch
        {
            WallpaperKind.Interactive => "NOVA Sample • Particles • WebGL",
            WallpaperKind.Video => "NOVA Sample • HDR • Loop",
            WallpaperKind.Image => "NOVA Sample • Ultra HD • Crisp",
            WallpaperKind.Animated => "NOVA Sample • Retro • Loop",
            WallpaperKind.Model => "NOVA Sample • Direct3D • 3D",
            _ => "NOVA Sample"
        }) : (wp.Source?.AcquiredVia switch
        {
            "browser_download" => $"Downloaded • {kindStr}",
            "manual_import" => $"Imported • {kindStr}",
            _ => $"Local • {kindStr}"
        });

        return new WallpaperCardViewModel
        {
            Id = wp.Id,
            Uid = wp.Uid,
            Title = wp.Title,
            Kind = wp.Kind,
            KindDisplay = kindStr,
            EngineId = wp.EngineId,
            ResolutionDisplay = res,
            FpsDisplay = fps,
            ResourceClass = wp.ResourceClass,
            ResourceClassDisplay = rc,
            Creator = wp.Source?.Creator ?? "NOVA",
            Licence = wp.Source?.LicenceName ?? "Free",
            Description = wp.Source?.AttributionText ?? wp.Title,
            GradientStart = startColor,
            GradientEnd = endColor,
            Tags = tags,
            IsFavorite = wp.IsFavorite,
            LastAppliedDisplay = wp.LastAppliedAt?.ToLocalTime().ToString("g"),
            ThumbnailPath = thumb,
            IsSampleContent = wp.Source?.AcquiredVia == "catalogue"
        };
    }
}
