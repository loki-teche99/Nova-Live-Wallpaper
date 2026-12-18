// Nova.Library – Package Format (.nova) and Wallpaper Studio Engine
// Blueprint: Section 15 – Package format (.nova) and Wallpaper Studio, Security T-16, T-40

using System.IO.Compression;
using System.Text.Json;
using Nova.Core;

namespace Nova.Library.Services;

public sealed record PackageManifest
{
    public int Schema { get; init; } = 1;
    public string Title { get; init; } = string.Empty;
    public string Kind { get; init; } = "interactive";
    public string Engine { get; init; } = "web";
    public string Author { get; init; } = "NOVA Creator";
    public string Version { get; init; } = "1.0.0";
    public string Entrypoint { get; init; } = "index.html";
    public string? Description { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = [];
}

public static class PackageService
{
    private const long MaxUncompressedBytes = 500L * 1024 * 1024; // 500 MB uncompressed limit
    private const int MaxCompressionRatio = 100;

    private static readonly HashSet<string> DisallowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".dll", ".com", ".bat", ".cmd", ".vbs", ".ps1", ".scr", ".pif", ".msi", ".sys", ".cpl", ".hta"
    };

    public static Result<PackageManifest> ValidatePackage(string packagePath)
    {
        if (string.IsNullOrWhiteSpace(packagePath) || !File.Exists(packagePath))
            return Result<PackageManifest>.Fail(NovaErrorCode.FileNotFound, $"Package file not found: {packagePath}");

        try
        {
            using var zip = ZipFile.OpenRead(packagePath);

            long totalUncompressed = 0;
            long totalCompressed = 0;

            // 1. Scan entries for security hazards (path traversal, zip bombs, forbidden executables)
            foreach (var entry in zip.Entries)
            {
                // Path traversal check
                if (entry.FullName.Contains("..") || entry.FullName.StartsWith('/') || entry.FullName.StartsWith('\\'))
                {
                    return Result<PackageManifest>.Fail(NovaErrorCode.PathTraversal, $"Illegal path traversal entry in package: {entry.FullName}");
                }

                // Forbidden executable check
                var ext = Path.GetExtension(entry.FullName);
                if (DisallowedExtensions.Contains(ext))
                {
                    return Result<PackageManifest>.Fail(NovaErrorCode.FileTypeRejected, $"Disallowed executable file in package: {entry.FullName}");
                }

                totalUncompressed += entry.Length;
                totalCompressed += entry.CompressedLength;

                if (totalUncompressed > MaxUncompressedBytes)
                {
                    return Result<PackageManifest>.Fail(NovaErrorCode.ArchiveBomb, "Package exceeds maximum uncompressed size limit (500 MB).");
                }
            }

            if (totalCompressed > 0 && (totalUncompressed / totalCompressed) > MaxCompressionRatio)
            {
                return Result<PackageManifest>.Fail(NovaErrorCode.ArchiveBomb, "Potential zip bomb detected: compression ratio exceeds 100:1.");
            }

            // 2. Validate manifest.json at root
            var manifestEntry = zip.GetEntry("manifest.json");
            if (manifestEntry == null)
            {
                return Result<PackageManifest>.Fail(NovaErrorCode.PackageManifestInvalid, "Package is missing manifest.json at root.");
            }

            using var reader = new StreamReader(manifestEntry.Open());
            var json = reader.ReadToEnd();

            var manifest = JsonSerializer.Deserialize<PackageManifest>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            if (manifest == null)
            {
                return Result<PackageManifest>.Fail(NovaErrorCode.PackageManifestInvalid, "Failed to parse manifest.json.");
            }

            if (manifest.Schema != 1)
            {
                return Result<PackageManifest>.Fail(NovaErrorCode.PackageManifestInvalid, $"Unsupported package schema version: {manifest.Schema}");
            }

            if (string.IsNullOrWhiteSpace(manifest.Title))
            {
                return Result<PackageManifest>.Fail(NovaErrorCode.PackageManifestInvalid, "Package title cannot be empty.");
            }

            if (string.IsNullOrWhiteSpace(manifest.Entrypoint))
            {
                return Result<PackageManifest>.Fail(NovaErrorCode.PackageManifestInvalid, "Package entrypoint cannot be empty.");
            }

            // 3. Verify entrypoint file exists in the package
            var entrypointFile = zip.GetEntry(manifest.Entrypoint);
            if (entrypointFile == null)
            {
                return Result<PackageManifest>.Fail(NovaErrorCode.PackageManifestInvalid, $"Entrypoint file \"{manifest.Entrypoint}\" not found inside package.");
            }

            return Result<PackageManifest>.Ok(manifest);
        }
        catch (Exception ex)
        {
            return Result<PackageManifest>.Fail(NovaErrorCode.PackageInvalid, $"Invalid package archive: {ex.Message}");
        }
    }

    public static Result<string> BuildPackage(
        string outputNovaPath,
        PackageManifest manifest,
        IReadOnlyDictionary<string, byte[]> files)
    {
        try
        {
            var dir = Path.GetDirectoryName(outputNovaPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            if (File.Exists(outputNovaPath)) File.Delete(outputNovaPath);

            using (var zip = ZipFile.Open(outputNovaPath, ZipArchiveMode.Create))
            {
                // Write manifest.json
                var manifestJson = JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true });
                var manifestEntry = zip.CreateEntry("manifest.json", CompressionLevel.Optimal);
                using (var writer = new StreamWriter(manifestEntry.Open()))
                {
                    writer.Write(manifestJson);
                }

                // Write file entries
                foreach (var (relPath, content) in files)
                {
                    var fileEntry = zip.CreateEntry(relPath, CompressionLevel.Optimal);
                    using var stream = fileEntry.Open();
                    stream.Write(content);
                }
            }

            return Result<string>.Ok(outputNovaPath);
        }
        catch (Exception ex)
        {
            return Result<string>.Fail(NovaErrorCode.InternalError, $"Failed to build package: {ex.Message}");
        }
    }

    public static Result<string> ExtractPackage(string packagePath, string targetDirectory)
    {
        var validation = ValidatePackage(packagePath);
        if (validation.IsFailure) return Result<string>.Fail(validation.Error);

        try
        {
            Directory.CreateDirectory(targetDirectory);
            ZipFile.ExtractToDirectory(packagePath, targetDirectory, overwriteFiles: true);
            return Result<string>.Ok(targetDirectory);
        }
        catch (Exception ex)
        {
            return Result<string>.Fail(NovaErrorCode.InternalError, $"Failed to extract package: {ex.Message}");
        }
    }
}
