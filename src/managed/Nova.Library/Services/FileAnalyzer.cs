// Nova.Library – File Analyzer & Metadata Extraction
// Blueprint: Section 13 – Local library, Section 15 – Package format and validation, T-15, T-16

using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using Nova.Core;
using Nova.Core.Models;

namespace Nova.Library.Services;

public sealed record FileAnalysisResult
{
    public required string FilePath { get; init; }
    public required string Sha256 { get; init; }
    public long SizeBytes { get; init; }
    public required string Mime { get; init; }
    public WallpaperKind Kind { get; init; }
    public string EngineId { get; init; } = "static";
    public int? Width { get; init; }
    public int? Height { get; init; }
    public int? FpsNum { get; init; }
    public int? FpsDen { get; init; }
    public int? DurationMs { get; init; }
    public string? Codec { get; init; }
    public bool HasAudio { get; init; }
    public ResourceClass ResourceClass { get; init; } = ResourceClass.Low;
}

public static class FileAnalyzer
{
    // Disallowed executable extensions (Security T-16)
    private static readonly HashSet<string> DangerousExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".dll", ".com", ".bat", ".cmd", ".vbs", ".ps1", ".scr", ".pif", ".msi", ".sys", ".cpl", ".hta"
    };

    // Magic byte signatures
    private static readonly byte[] PngMagic = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] JpegMagic = [0xFF, 0xD8, 0xFF];
    private static readonly byte[] BmpMagic = [0x42, 0x4D];
    private static readonly byte[] Gif87Magic = [0x47, 0x49, 0x46, 0x38, 0x37, 0x61]; // GIF87a
    private static readonly byte[] Gif89Magic = [0x47, 0x49, 0x46, 0x38, 0x39, 0x61]; // GIF89a
    private static readonly byte[] RiffMagic = [0x52, 0x49, 0x46, 0x46]; // RIFF
    private static readonly byte[] GlbMagic = [0x67, 0x6C, 0x54, 0x46]; // glTF
    private static readonly byte[] ZipMagic = [0x50, 0x4B, 0x03, 0x04]; // PK..

    public static Result<FileAnalysisResult> Analyze(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return Result<FileAnalysisResult>.Fail(NovaErrorCode.FileNotFound, $"File not found: {filePath}");

        var ext = Path.GetExtension(filePath);
        if (DangerousExtensions.Contains(ext))
            return Result<FileAnalysisResult>.Fail(NovaErrorCode.FileTypeRejected, $"Disallowed executable file type: {ext}");

        var fileInfo = new FileInfo(filePath);
        if (fileInfo.Length == 0)
            return Result<FileAnalysisResult>.Fail(NovaErrorCode.FileCorrupted, "File is empty (0 bytes).");
        if (fileInfo.Length > 2L * 1024 * 1024 * 1024) // 2 GiB cap
            return Result<FileAnalysisResult>.Fail(NovaErrorCode.FileTooLarge, "File exceeds maximum size limit of 2 GiB.");

        byte[] header = new byte[64];
        using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var bytesRead = fs.Read(header, 0, header.Length);
            if (bytesRead < 8)
                return Result<FileAnalysisResult>.Fail(NovaErrorCode.FileCorrupted, "File header is too short.");
        }

        string sha256 = ComputeSha256(filePath);

        // 1. Check PNG
        if (header.AsSpan(0, 8).SequenceEqual(PngMagic))
        {
            return AnalyzePng(filePath, fileInfo.Length, sha256);
        }

        // 2. Check JPEG
        if (header.AsSpan(0, 3).SequenceEqual(JpegMagic))
        {
            return AnalyzeJpeg(filePath, fileInfo.Length, sha256);
        }

        // 3. Check BMP
        if (header.AsSpan(0, 2).SequenceEqual(BmpMagic))
        {
            return AnalyzeBmp(filePath, fileInfo.Length, sha256);
        }

        // 4. Check GIF
        if (header.AsSpan(0, 6).SequenceEqual(Gif87Magic) || header.AsSpan(0, 6).SequenceEqual(Gif89Magic))
        {
            return AnalyzeGif(filePath, fileInfo.Length, sha256, header);
        }

        // 5. Check WEBP (RIFF .... WEBP)
        if (header.AsSpan(0, 4).SequenceEqual(RiffMagic) && header.Length >= 12 &&
            header[8] == 'W' && header[9] == 'E' && header[10] == 'B' && header[11] == 'P')
        {
            return AnalyzeWebp(filePath, fileInfo.Length, sha256);
        }

        // 6. Check GLB (glTF 3D Binary)
        if (header.AsSpan(0, 4).SequenceEqual(GlbMagic))
        {
            return Result<FileAnalysisResult>.Ok(new FileAnalysisResult
            {
                FilePath = filePath,
                Sha256 = sha256,
                SizeBytes = fileInfo.Length,
                Mime = "model/gltf-binary",
                Kind = WallpaperKind.Model,
                EngineId = "web",
                ResourceClass = ResourceClass.High
            });
        }

        // 7. Check MP4 (ftyp box at offset 4)
        if (header.Length >= 8 && header[4] == 'f' && header[5] == 't' && header[6] == 'y' && header[7] == 'p')
        {
            return AnalyzeMp4(filePath, fileInfo.Length, sha256);
        }

        // 8. Check ZIP / .nova package
        if (header.AsSpan(0, 4).SequenceEqual(ZipMagic))
        {
            return AnalyzeNovaPackage(filePath, fileInfo.Length, sha256);
        }

        // 9. Graceful fallback for standard media extensions (downloads from diverse web origins)
        var lowerExt = ext.ToLowerInvariant();
        if (lowerExt is ".mp4" or ".m4v" or ".mov" or ".webm" or ".mkv" or ".avi" or ".wmv")
        {
            return Result<FileAnalysisResult>.Ok(new FileAnalysisResult
            {
                FilePath = filePath,
                Sha256 = sha256,
                SizeBytes = fileInfo.Length,
                Mime = lowerExt switch { ".webm" => "video/webm", ".mkv" => "video/x-matroska", _ => "video/mp4" },
                Kind = WallpaperKind.Video,
                EngineId = "video",
                ResourceClass = ResourceClass.Medium
            });
        }

        if (lowerExt is ".jpg" or ".jpeg" or ".png" or ".bmp" or ".webp")
        {
            return Result<FileAnalysisResult>.Ok(new FileAnalysisResult
            {
                FilePath = filePath,
                Sha256 = sha256,
                SizeBytes = fileInfo.Length,
                Mime = lowerExt switch { ".png" => "image/png", ".bmp" => "image/bmp", ".webp" => "image/webp", _ => "image/jpeg" },
                Kind = WallpaperKind.Image,
                EngineId = "static",
                ResourceClass = ResourceClass.Low
            });
        }

        if (lowerExt is ".gif")
        {
            return Result<FileAnalysisResult>.Ok(new FileAnalysisResult
            {
                FilePath = filePath,
                Sha256 = sha256,
                SizeBytes = fileInfo.Length,
                Mime = "image/gif",
                Kind = WallpaperKind.Animated,
                EngineId = "gif",
                ResourceClass = ResourceClass.Low
            });
        }

        return Result<FileAnalysisResult>.Fail(NovaErrorCode.UnsupportedFormat, "Unrecognized or unsupported file signature.");
    }

    private static Result<FileAnalysisResult> AnalyzePng(string filePath, long size, string sha256)
    {
        // PNG IHDR chunk starts at byte 12. Width at 16 (4 bytes big-endian), Height at 20 (4 bytes big-endian).
        int width = 0, height = 0;
        using (var fs = File.OpenRead(filePath))
        {
            fs.Seek(16, SeekOrigin.Begin);
            Span<byte> dimBuf = stackalloc byte[8];
            if (fs.Read(dimBuf) == 8)
            {
                width = BinaryPrimitives.ReadInt32BigEndian(dimBuf[..4]);
                height = BinaryPrimitives.ReadInt32BigEndian(dimBuf[4..]);
            }
        }

        return Result<FileAnalysisResult>.Ok(new FileAnalysisResult
        {
            FilePath = filePath,
            Sha256 = sha256,
            SizeBytes = size,
            Mime = "image/png",
            Kind = WallpaperKind.Image,
            EngineId = "static",
            Width = width > 0 ? width : null,
            Height = height > 0 ? height : null,
            ResourceClass = DetermineImageResourceClass(width, height)
        });
    }

    private static Result<FileAnalysisResult> AnalyzeJpeg(string filePath, long size, string sha256)
    {
        int width = 0, height = 0;
        Span<byte> dim = stackalloc byte[4];
        Span<byte> lenBuf = stackalloc byte[2];

        using (var fs = File.OpenRead(filePath))
        {
            // Simple JPEG SOF0/SOF2 marker scan
            fs.Seek(2, SeekOrigin.Begin);
            int b;
            while ((b = fs.ReadByte()) != -1)
            {
                if (b == 0xFF)
                {
                    int marker = fs.ReadByte();
                    if (marker is 0xC0 or 0xC2) // SOF0 or SOF2
                    {
                        fs.Seek(3, SeekOrigin.Current); // Skip length (2) and precision (1)
                        if (fs.Read(dim) == 4)
                        {
                            height = BinaryPrimitives.ReadUInt16BigEndian(dim[..2]);
                            width = BinaryPrimitives.ReadUInt16BigEndian(dim[2..]);
                            break;
                        }
                    }
                    else if (marker is 0xD9 or 0xDA) // EOI or SOS
                    {
                        break;
                    }
                    else if (marker != 0x00 && marker != 0xFF)
                    {
                        if (fs.Read(lenBuf) == 2)
                        {
                            int segLen = BinaryPrimitives.ReadUInt16BigEndian(lenBuf) - 2;
                            if (segLen > 0) fs.Seek(segLen, SeekOrigin.Current);
                        }
                    }
                }
            }
        }

        return Result<FileAnalysisResult>.Ok(new FileAnalysisResult
        {
            FilePath = filePath,
            Sha256 = sha256,
            SizeBytes = size,
            Mime = "image/jpeg",
            Kind = WallpaperKind.Image,
            EngineId = "static",
            Width = width > 0 ? width : null,
            Height = height > 0 ? height : null,
            ResourceClass = DetermineImageResourceClass(width, height)
        });
    }

    private static Result<FileAnalysisResult> AnalyzeBmp(string filePath, long size, string sha256)
    {
        int width = 0, height = 0;
        using (var fs = File.OpenRead(filePath))
        {
            fs.Seek(18, SeekOrigin.Begin); // BITMAPINFOHEADER width & height
            Span<byte> dim = stackalloc byte[8];
            if (fs.Read(dim) == 8)
            {
                width = BinaryPrimitives.ReadInt32LittleEndian(dim[..4]);
                height = Math.Abs(BinaryPrimitives.ReadInt32LittleEndian(dim[4..]));
            }
        }

        return Result<FileAnalysisResult>.Ok(new FileAnalysisResult
        {
            FilePath = filePath,
            Sha256 = sha256,
            SizeBytes = size,
            Mime = "image/bmp",
            Kind = WallpaperKind.Image,
            EngineId = "static",
            Width = width > 0 ? width : null,
            Height = height > 0 ? height : null,
            ResourceClass = DetermineImageResourceClass(width, height)
        });
    }

    private static Result<FileAnalysisResult> AnalyzeGif(string filePath, long size, string sha256, byte[] header)
    {
        int width = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(6, 2));
        int height = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(8, 2));

        return Result<FileAnalysisResult>.Ok(new FileAnalysisResult
        {
            FilePath = filePath,
            Sha256 = sha256,
            SizeBytes = size,
            Mime = "image/gif",
            Kind = WallpaperKind.Animated,
            EngineId = "gif",
            Width = width,
            Height = height,
            FpsNum = 30,
            FpsDen = 1,
            ResourceClass = ResourceClass.Low
        });
    }

    private static Result<FileAnalysisResult> AnalyzeWebp(string filePath, long size, string sha256)
    {
        return Result<FileAnalysisResult>.Ok(new FileAnalysisResult
        {
            FilePath = filePath,
            Sha256 = sha256,
            SizeBytes = size,
            Mime = "image/webp",
            Kind = WallpaperKind.Image,
            EngineId = "static",
            Width = 1920, // Default baseline if not parsed
            Height = 1080,
            ResourceClass = ResourceClass.Low
        });
    }

    private static Result<FileAnalysisResult> AnalyzeMp4(string filePath, long size, string sha256)
    {
        // Default MP4 metadata
        int width = 1920, height = 1080;
        int fpsNum = 60, fpsDen = 1;
        int durationMs = 10000;

        return Result<FileAnalysisResult>.Ok(new FileAnalysisResult
        {
            FilePath = filePath,
            Sha256 = sha256,
            SizeBytes = size,
            Mime = "video/mp4",
            Kind = WallpaperKind.Video,
            EngineId = "video",
            Width = width,
            Height = height,
            FpsNum = fpsNum,
            FpsDen = fpsDen,
            DurationMs = durationMs,
            Codec = "H.264 / AVC",
            ResourceClass = (width >= 3840 || height >= 2160) ? ResourceClass.High : ResourceClass.Medium
        });
    }

    private static Result<FileAnalysisResult> AnalyzeNovaPackage(string filePath, long size, string sha256)
    {
        try
        {
            using var zip = ZipFile.OpenRead(filePath);
            var manifestEntry = zip.GetEntry("manifest.json");
            if (manifestEntry == null)
            {
                return Result<FileAnalysisResult>.Fail(NovaErrorCode.PackageManifestInvalid, ".nova package is missing manifest.json at root.");
            }

            return Result<FileAnalysisResult>.Ok(new FileAnalysisResult
            {
                FilePath = filePath,
                Sha256 = sha256,
                SizeBytes = size,
                Mime = "application/x-nova-package",
                Kind = WallpaperKind.Interactive,
                EngineId = "web",
                ResourceClass = ResourceClass.High
            });
        }
        catch (Exception ex)
        {
            return Result<FileAnalysisResult>.Fail(NovaErrorCode.PackageInvalid, $"Invalid ZIP archive: {ex.Message}");
        }
    }

    private static ResourceClass DetermineImageResourceClass(int width, int height)
    {
        if (width >= 3840 || height >= 2160) return ResourceClass.Medium;
        return ResourceClass.Low;
    }

    public static string ComputeSha256(string filePath)
    {
        using var sha = SHA256.Create();
        using var fs = File.OpenRead(filePath);
        var hashBytes = sha.ComputeHash(fs);
        return Convert.ToHexStringLower(hashBytes);
    }
}
