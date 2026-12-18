// Nova.Contracts – Universal Apply Pipeline Stage Trace Logger
// Writes flushed stage events immediately to LocalState\Logs\nova-apply-trace-<date>.log

using System.Text;

namespace Nova.Contracts;

public static class ApplyTrace
{
    private static readonly Lock _lock = new();
    private static readonly AsyncLocal<string?> _asyncCid = new();

    public static string CurrentCorrelationId
    {
        get => _asyncCid.Value ?? "--------";
        set => _asyncCid.Value = value;
    }

    public static string NewCorrelationId()
    {
        var cid = Guid.NewGuid().ToString("N")[..8];
        _asyncCid.Value = cid;
        return cid;
    }

    public static string GetLogDirectory()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var pkgPath = Path.Combine(localAppData, "Packages", "MadeByLokesh.NOVALiveWallpapers_d4xnygzcj6ts8", "LocalState", "Logs");
        if (Directory.Exists(Path.Combine(localAppData, "Packages", "MadeByLokesh.NOVALiveWallpapers_d4xnygzcj6ts8", "LocalState")))
        {
            Directory.CreateDirectory(pkgPath);
            return pkgPath;
        }

        var appPath = Path.Combine(localAppData, "NOVA Live", "Logs");
        Directory.CreateDirectory(appPath);
        return appPath;
    }

    public static void Log(string component, string stage, string? details = null, string? correlationId = null)
    {
        var cid = correlationId ?? _asyncCid.Value ?? "--------";
        var now = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz");
        var pid = Environment.ProcessId;
        var tid = Environment.CurrentManagedThreadId;
        var line = $"[{now}] [CID:{cid}] [PID:{pid} TID:{tid}] [{component}] {stage}" + (string.IsNullOrEmpty(details) ? "" : $" | {details}");

        System.Diagnostics.Debug.WriteLine(line);

        lock (_lock)
        {
            try
            {
                var dir = GetLogDirectory();
                var today = DateTime.UtcNow.ToString("yyyyMMdd");
                var path = Path.Combine(dir, $"nova-apply-trace-{today}.log");
                File.AppendAllText(path, line + Environment.NewLine, Encoding.UTF8);

                // Also write to fallback unpackaged folder if packaged path was used
                var fallbackDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NOVA Live", "Logs");
                Directory.CreateDirectory(fallbackDir);
                var fallbackPath = Path.Combine(fallbackDir, $"nova-apply-trace-{today}.log");
                if (!string.Equals(fallbackPath, path, StringComparison.OrdinalIgnoreCase))
                {
                    File.AppendAllText(fallbackPath, line + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch
            {
                // Never crash tracing
            }
        }
    }
}
