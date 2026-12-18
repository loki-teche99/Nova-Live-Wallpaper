// Nova.Library – Sample Wallpapers and Procedural Catalog
// Blueprint: Section 13 – Local library, Section 17.3 – Home and Library screens

using Nova.Core.Models;

namespace Nova.Library.Models;

/// <summary>
/// Sample wallpaper catalog metadata for first-run experience and featured showcases.
/// </summary>
public static class SampleWallpapers
{
    public static readonly IReadOnlyList<Wallpaper> Catalog =
    [
        new Wallpaper
        {
            Id = 1,
            Uid = Guid.Parse("11111111-1111-1111-1111-111111110001"),
            Title = "NOVA Aurora Borealis",
            Kind = WallpaperKind.Interactive,
            EngineId = "web",
            ResourceClass = ResourceClass.Medium,
            ResourceClassSource = ResourceClassSource.Measured,
            ImportedAt = DateTimeOffset.UtcNow.AddDays(-10),
            IsFavorite = true,
            PrimaryFile = new WallpaperFile
            {
                Id = 1,
                WallpaperId = 1,
                Role = "original",
                RelPath = "samples/aurora-borealis/index.html",
                Sha256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855",
                SizeBytes = 2_450_000,
                Width = 3840,
                Height = 2160,
                FpsNum = 60,
                FpsDen = 1,
                Mime = "text/html",
                Codec = "WebGL",
                Status = "present"
            },
            Source = new WallpaperSource
            {
                WallpaperId = 1,
                AcquiredVia = "catalogue",
                Creator = "NOVA Team",
                LicenceName = "CC0 1.0 Universal",
                AttributionText = "Flagship NOVA Aurora interactive particle engine",
                LicenceStatus = "verified_package"
            }
        },
        new Wallpaper
        {
            Id = 2,
            Uid = Guid.Parse("11111111-1111-1111-1111-111111110002"),
            Title = "Cyberpunk Megacity Rain",
            Kind = WallpaperKind.Video,
            EngineId = "video",
            ResourceClass = ResourceClass.High,
            ResourceClassSource = ResourceClassSource.Measured,
            ImportedAt = DateTimeOffset.UtcNow.AddDays(-8),
            IsFavorite = true,
            PrimaryFile = new WallpaperFile
            {
                Id = 2,
                WallpaperId = 2,
                Role = "original",
                RelPath = "samples/cyberpunk-city/city.mp4",
                Sha256 = "c2b5d44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b812",
                SizeBytes = 48_500_000,
                Width = 3840,
                Height = 2160,
                FpsNum = 60,
                FpsDen = 1,
                DurationMs = 15_000,
                Mime = "video/mp4",
                Codec = "H.264",
                Bitrate = 25_000_000,
                HasAudio = false,
                Status = "present"
            },
            Source = new WallpaperSource
            {
                WallpaperId = 2,
                AcquiredVia = "catalogue",
                Creator = "Kavita Ray",
                LicenceName = "Pexels License",
                AttributionText = "Futuristic skyscraper nightscape with dynamic rain and neon reflections",
                LicenceStatus = "verified_package"
            }
        },
        new Wallpaper
        {
            Id = 3,
            Uid = Guid.Parse("11111111-1111-1111-1111-111111110003"),
            Title = "Deep Space Nebula",
            Kind = WallpaperKind.Video,
            EngineId = "video",
            ResourceClass = ResourceClass.Medium,
            ResourceClassSource = ResourceClassSource.Measured,
            ImportedAt = DateTimeOffset.UtcNow.AddDays(-7),
            IsFavorite = false,
            PrimaryFile = new WallpaperFile
            {
                Id = 3,
                WallpaperId = 3,
                Role = "original",
                RelPath = "samples/cyberpunk-rain/rain.mp4",
                Sha256 = "a1b5d44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b834",
                SizeBytes = 32_100_000,
                Width = 3840,
                Height = 2160,
                FpsNum = 30,
                FpsDen = 1,
                DurationMs = 20_000,
                Mime = "video/mp4",
                Codec = "H.264",
                Bitrate = 14_000_000,
                HasAudio = false,
                Status = "present"
            },
            Source = new WallpaperSource
            {
                WallpaperId = 3,
                AcquiredVia = "catalogue",
                Creator = "NASA / ESA Hubble Heritage Team",
                LicenceName = "Public Domain",
                AttributionText = "Cosmic dust columns and star-forming nebula in ultra high definition",
                LicenceStatus = "verified_package"
            }
        },
        new Wallpaper
        {
            Id = 4,
            Uid = Guid.Parse("11111111-1111-1111-1111-111111110004"),
            Title = "Tokyo Twilight Boulevard",
            Kind = WallpaperKind.Video,
            EngineId = "video",
            ResourceClass = ResourceClass.Medium,
            ResourceClassSource = ResourceClassSource.Measured,
            ImportedAt = DateTimeOffset.UtcNow.AddDays(-6),
            IsFavorite = false,
            PrimaryFile = new WallpaperFile
            {
                Id = 4,
                WallpaperId = 4,
                Role = "original",
                RelPath = "samples/cyberpunk-city/city.mp4",
                Sha256 = "f4c5d44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b856",
                SizeBytes = 28_400_000,
                Width = 2560,
                Height = 1440,
                FpsNum = 60,
                FpsDen = 1,
                DurationMs = 12_000,
                Mime = "video/mp4",
                Codec = "H.264",
                Bitrate = 18_000_000,
                HasAudio = false,
                Status = "present"
            },
            Source = new WallpaperSource
            {
                WallpaperId = 4,
                AcquiredVia = "catalogue",
                Creator = "Daiki Tanaka",
                LicenceName = "Pixabay License",
                AttributionText = "Shibuya street crossing during golden hour twilight",
                LicenceStatus = "verified_package"
            }
        },
        new Wallpaper
        {
            Id = 5,
            Uid = Guid.Parse("11111111-1111-1111-1111-111111110005"),
            Title = "Misty Pine Forest",
            Kind = WallpaperKind.Image,
            EngineId = "static",
            ResourceClass = ResourceClass.Low,
            ResourceClassSource = ResourceClassSource.Measured,
            ImportedAt = DateTimeOffset.UtcNow.AddDays(-5),
            IsFavorite = true,
            PrimaryFile = new WallpaperFile
            {
                Id = 5,
                WallpaperId = 5,
                Role = "original",
                RelPath = "samples/neon-sunset/sunset.png",
                Sha256 = "e9a5d44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b878",
                SizeBytes = 12_600_000,
                Width = 3840,
                Height = 2160,
                Mime = "image/png",
                Status = "present"
            },
            Source = new WallpaperSource
            {
                WallpaperId = 5,
                AcquiredVia = "catalogue",
                Creator = "Elias V.",
                LicenceName = "Unsplash License",
                AttributionText = "Dramatic alpine mist flowing through dense evergreen firs",
                LicenceStatus = "verified_package"
            }
        },
        new Wallpaper
        {
            Id = 6,
            Uid = Guid.Parse("11111111-1111-1111-1111-111111110006"),
            Title = "Abstract Quantum Fluid",
            Kind = WallpaperKind.Interactive,
            EngineId = "web",
            ResourceClass = ResourceClass.Medium,
            ResourceClassSource = ResourceClassSource.Measured,
            ImportedAt = DateTimeOffset.UtcNow.AddDays(-4),
            IsFavorite = false,
            PrimaryFile = new WallpaperFile
            {
                Id = 6,
                WallpaperId = 6,
                Role = "original",
                RelPath = "packages/web-runtime/webgl-fluid.html",
                Sha256 = "b8a5d44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b890",
                SizeBytes = 1_850_000,
                Width = 3840,
                Height = 2160,
                FpsNum = 60,
                FpsDen = 1,
                Mime = "text/html",
                Codec = "WebGL / GLSL",
                Status = "present"
            },
            Source = new WallpaperSource
            {
                WallpaperId = 6,
                AcquiredVia = "catalogue",
                Creator = "NOVA Labs",
                LicenceName = "MIT License",
                AttributionText = "GPU accelerated Navier-Stokes fluid simulation with cursor interaction",
                LicenceStatus = "verified_package"
            }
        },
        new Wallpaper
        {
            Id = 7,
            Uid = Guid.Parse("11111111-1111-1111-1111-111111110007"),
            Title = "Solar Flare Coronal Mass",
            Kind = WallpaperKind.Interactive,
            EngineId = "web",
            ResourceClass = ResourceClass.High,
            ResourceClassSource = ResourceClassSource.Measured,
            ImportedAt = DateTimeOffset.UtcNow.AddDays(-3),
            IsFavorite = false,
            PrimaryFile = new WallpaperFile
            {
                Id = 7,
                WallpaperId = 7,
                Role = "original",
                RelPath = "packages/web-runtime/generative-stars.html",
                Sha256 = "d7a5d44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b811",
                SizeBytes = 42_000_000,
                Width = 3840,
                Height = 2160,
                FpsNum = 60,
                FpsDen = 1,
                DurationMs = 18_000,
                Mime = "text/html",
                Codec = "WebGL",
                Bitrate = 22_000_000,
                HasAudio = false,
                Status = "present"
            },
            Source = new WallpaperSource
            {
                WallpaperId = 7,
                AcquiredVia = "catalogue",
                Creator = "NASA Solar Dynamics Observatory",
                LicenceName = "Public Domain",
                AttributionText = "Extreme ultraviolet magnetic loops and solar prominences in 4K",
                LicenceStatus = "verified_package"
            }
        },
        new Wallpaper
        {
            Id = 8,
            Uid = Guid.Parse("11111111-1111-1111-1111-111111110008"),
            Title = "Retro Synthwave Sunset",
            Kind = WallpaperKind.Interactive,
            EngineId = "web",
            ResourceClass = ResourceClass.Low,
            ResourceClassSource = ResourceClassSource.Measured,
            ImportedAt = DateTimeOffset.UtcNow.AddDays(-2),
            IsFavorite = true,
            PrimaryFile = new WallpaperFile
            {
                Id = 8,
                WallpaperId = 8,
                Role = "original",
                RelPath = "packages/web-runtime/audio-visualizer.html",
                Sha256 = "c6a5d44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b822",
                SizeBytes = 8_200_000,
                Width = 1920,
                Height = 1080,
                FpsNum = 30,
                FpsDen = 1,
                DurationMs = 6_000,
                Mime = "text/html",
                Codec = "Canvas2D",
                Status = "present"
            },
            Source = new WallpaperSource
            {
                WallpaperId = 8,
                AcquiredVia = "catalogue",
                Creator = "Outrun Media",
                LicenceName = "CC BY-SA 4.0",
                AttributionText = "1980s retrowave wireframe horizon with gradient sun and palms",
                LicenceStatus = "verified_package"
            }
        },
        new Wallpaper
        {
            Id = 9,
            Uid = Guid.Parse("11111111-1111-1111-1111-111111110009"),
            Title = "Icelandic Glacier Lagoon",
            Kind = WallpaperKind.Image,
            EngineId = "static",
            ResourceClass = ResourceClass.Low,
            ResourceClassSource = ResourceClassSource.Measured,
            ImportedAt = DateTimeOffset.UtcNow.AddDays(-1),
            IsFavorite = false,
            PrimaryFile = new WallpaperFile
            {
                Id = 9,
                WallpaperId = 9,
                Role = "original",
                RelPath = "samples/neon-sunset/sunset.png",
                Sha256 = "a5a5d44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b833",
                SizeBytes = 9_800_000,
                Width = 3840,
                Height = 2160,
                Mime = "image/png",
                Status = "present"
            },
            Source = new WallpaperSource
            {
                WallpaperId = 9,
                AcquiredVia = "catalogue",
                Creator = "Jokulsarlon Tours",
                LicenceName = "Wikimedia Commons CC-BY 3.0",
                AttributionText = "Crystal blue icebergs floating in volcanic glacial waters",
                LicenceStatus = "verified_package"
            }
        },
        new Wallpaper
        {
            Id = 10,
            Uid = Guid.Parse("11111111-1111-1111-1111-111111110010"),
            Title = "Floating Shinto Shrine",
            Kind = WallpaperKind.Interactive,
            EngineId = "web",
            ResourceClass = ResourceClass.Medium,
            ResourceClassSource = ResourceClassSource.Measured,
            ImportedAt = DateTimeOffset.UtcNow,
            IsFavorite = true,
            PrimaryFile = new WallpaperFile
            {
                Id = 10,
                WallpaperId = 10,
                Role = "original",
                RelPath = "packages/web-runtime/index.html",
                Sha256 = "f3a5d44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b844",
                SizeBytes = 15_400_000,
                Width = 2560,
                Height = 1440,
                FpsNum = 60,
                FpsDen = 1,
                Mime = "text/html",
                Codec = "WebGL",
                Status = "present"
            },
            Source = new WallpaperSource
            {
                WallpaperId = 10,
                AcquiredVia = "catalogue",
                Creator = "Poly Haven",
                LicenceName = "CC0 1.0 Universal",
                AttributionText = "Interactive 3D Torii gate in water with floating cherry blossom petals",
                LicenceStatus = "verified_package"
            }
        }
    ];
}
