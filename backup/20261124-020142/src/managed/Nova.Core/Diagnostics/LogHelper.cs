// Nova.Core – Unified Diagnostic Logging Directory Resolver

namespace Nova.Core.Diagnostics;

public static class LogHelper
{
    public static string GetLogsDirectory()
    {
        try
        {
            // Check for MSIX Package LocalState first
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var packageDir = Path.Combine(localAppData, "Packages", "MadeByLokesh.NOVALiveWallpapers_d4xnygzcj6ts8", "LocalState", "Logs");
            if (Directory.Exists(Path.GetDirectoryName(packageDir)))
            {
                Directory.CreateDirectory(packageDir);
                return packageDir;
            }
        }
        catch { }

        // Standard local app data directory
        var localDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NOVA Live", "Logs");
        Directory.CreateDirectory(localDir);
        return localDir;
    }
}
