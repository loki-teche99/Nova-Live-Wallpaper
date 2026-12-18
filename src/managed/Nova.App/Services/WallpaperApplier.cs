// Nova.App – Wallpaper Applier Service
// Connects UI selections to DesktopWallpaperService (for static) and IAgentClient / nova-renderer (for live)

using System.Diagnostics;
using Nova.Contracts;
using Nova.Core;
using Nova.Core.Desktop;
using Nova.Core.Models;
using Nova.Library.Database;
using Serilog;

namespace Nova.App.Services;

public interface IWallpaperApplier
{
    Task<Result> ApplyAsync(int wallpaperId, string? targetMonitor = null, CancellationToken ct = default);
    Task<Result> StopAsync(string? targetMonitor = null, CancellationToken ct = default);
    Task<Result> EnsureAgentRunningAsync(CancellationToken ct = default);
}

public sealed class WallpaperApplier : IWallpaperApplier
{
    private readonly WallpaperRepository _repository;
    private readonly IDesktopWallpaperService _desktopWallpaperService;
    private readonly IAgentClient _agentClient;
    private readonly SemaphoreSlim _applyLock = new(1, 1);

    public WallpaperApplier(
        WallpaperRepository repository,
        IDesktopWallpaperService desktopWallpaperService,
        IAgentClient agentClient)
    {
        _repository = repository;
        _desktopWallpaperService = desktopWallpaperService;
        _agentClient = agentClient;
    }

    public async Task<Result> ApplyAsync(int wallpaperId, string? targetMonitor = null, CancellationToken ct = default)
    {
        await _applyLock.WaitAsync(ct);
        try
        {
            var wp = _repository.GetById(wallpaperId);
            if (wp == null)
            {
                return Result.Fail(NovaErrorCode.FileNotFound, $"Wallpaper ID {wallpaperId} not found in database.");
            }

            var rawPath = wp.PrimaryFile?.RelPath;
            if (string.IsNullOrWhiteSpace(rawPath))
            {
                return Result.Fail(NovaErrorCode.FileNotFound, $"No media file path registered for '{wp.Title}'.");
            }

            var resolvedPath = DesktopWallpaperService.ResolvePath(rawPath);
            if (!File.Exists(resolvedPath))
            {
                Log.Error("Wallpaper media file missing on disk: {RawPath} -> {ResolvedPath}", rawPath, resolvedPath);
                return Result.Fail(NovaErrorCode.FileNotFound, $"File not found on disk: {Path.GetFileName(rawPath)}");
            }

            var monitors = _desktopWallpaperService.GetMonitors();
            var monitorKey = targetMonitor ?? monitors.FirstOrDefault()?.DevicePath ?? @"\\.\DISPLAY1";

            // 1. Check whether wallpaper is a photo/image or live video
            bool isImage = wp.Kind == WallpaperKind.Image ||
                           wp.EngineId is "static" or "image" ||
                           _desktopWallpaperService.IsSupportedFormat(resolvedPath);

            if (isImage)
            {
                // If live Agent is connected, stop any active video renderer on this monitor so WorkerW is detached
                if (await _agentClient.EnsureConnectedAsync(100, ct))
                {
                    try
                    {
                        await _agentClient.SendStopWallpaperAsync(new StopWallpaperMessage(new[] { monitorKey }), ct);
                    }
                    catch { }
                }

                var setRes = _desktopWallpaperService.SetWallpaper(monitorKey, resolvedPath);
                if (setRes.IsFailure)
                {
                    Log.Error("Windows shell IDesktopWallpaper failed for '{Title}': {Error}", wp.Title, setRes.Error);
                    return Result.Fail(NovaErrorCode.AttachFailed, $"Failed to set image wallpaper: {setRes.Error.Message}");
                }

                _repository.RecordApplied(wp.Id, monitorKey);
                Log.Information("Windows shell IDesktopWallpaper updated successfully for image '{Title}' ({Path})", wp.Title, resolvedPath);
                return Result.Ok();
            }

            // 2. For live wallpapers (video, web, gif), ensure NOVA Agent background supervisor is running
            ApplyTrace.Log("WallpaperApplier", "ApplyVideoStart", $"Path: {resolvedPath}, Exists: {File.Exists(resolvedPath)}, Size: {new FileInfo(resolvedPath).Length}");
            ApplyTrace.Log("WallpaperApplier", "AgentEnsureStart");
            var agentReady = await EnsureAgentRunningAsync(ct);
            ApplyTrace.Log("WallpaperApplier", "AgentEnsureEnd", $"Success: {agentReady.IsSuccess}");
            if (agentReady.IsFailure)
            {
                Log.Error("Cannot apply wallpaper '{Title}': {Error}", wp.Title, agentReady.Error);
                return agentReady;
            }

            // 3. Dispatch SetWallpaper command to NOVA Agent supervisor via IPC
            var msg = new SetWallpaperMessage(wp.Uid, new[] { monitorKey }, "single");
            Log.Information("Sending SetWallpaperMessage for '{Title}' (UID: {Uid}) to Agent on monitor {Monitor}...",
                wp.Title, wp.Uid, monitorKey);

            ApplyTrace.Log("WallpaperApplier", "IpcSendStart", $"UID: {wp.Uid}, Monitor: {monitorKey}");
            var applyResult = await _agentClient.SendSetWallpaperResultAsync(msg, ct);
            ApplyTrace.Log("WallpaperApplier", "IpcSendEnd", $"Success: {applyResult.Success}");
            if (!applyResult.Success)
            {
                Log.Error("Agent failed to launch wallpaper session for '{Title}': {Error}", wp.Title, applyResult.ErrorMessage);
                return Result.Fail(NovaErrorCode.AttachFailed, applyResult.ErrorMessage ?? "Failed to apply wallpaper");
            }

            _repository.RecordApplied(wp.Id, monitorKey);
            Log.Information("Successfully applied live wallpaper '{Title}' ({Kind}/{Engine}) via Agent to {Monitor}",
                wp.Title, wp.Kind, wp.EngineId, monitorKey);
            return Result.Ok();
        }
        finally
        {
            _applyLock.Release();
        }
    }

    public async Task<Result> StopAsync(string? targetMonitor = null, CancellationToken ct = default)
    {
        var monitors = _desktopWallpaperService.GetMonitors();
        var monitorKey = targetMonitor ?? monitors.FirstOrDefault()?.DevicePath ?? @"\\.\DISPLAY1";

        try
        {
            if (await _agentClient.EnsureConnectedAsync(1000))
            {
                var stopSent = await _agentClient.SendStopWallpaperAsync(new StopWallpaperMessage(new[] { monitorKey }));
                Log.Information("Sent stop wallpaper to Agent: {Success}", stopSent);
                if (!stopSent)
                {
                    return Result.Fail(NovaErrorCode.AttachFailed, "Agent did not confirm that the wallpaper stopped.");
                }
            }
            else
            {
                return Result.Fail(NovaErrorCode.AgentNotRunning, "Could not connect to NOVA Agent to stop the wallpaper.");
            }
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Failed to send stop wallpaper message: {Message}", ex.Message);
            return Result.Fail(NovaErrorCode.IpcConnectionFailed, $"Failed to stop wallpaper: {ex.Message}");
        }

        // Clear active monitor assignment in repository
        _repository.ClearAssignment(monitorKey);
        return Result.Ok();
    }

    private static bool IsPackaged()
    {
        try
        {
            return Windows.ApplicationModel.Package.Current != null;
        }
        catch
        {
            return false;
        }
    }

    public async Task<Result> EnsureAgentRunningAsync(CancellationToken ct = default)
    {
        // 1. Fast path: check if already connected
        if (await _agentClient.EnsureConnectedAsync(300, ct))
        {
            Log.Debug("NOVA Agent is already running and connected via named pipe.");
            return Result.Ok();
        }

        string activationMethod = "Unknown";
        string? failureDetail = null;

        // 2. Packaged execution: attempt Windows FullTrustProcessLauncher
        if (IsPackaged())
        {
            try
            {
                activationMethod = "FullTrustProcessLauncher";
                Log.Information("App is packaged. Attempting FullTrustProcessLauncher (GroupId: 'Agent')...");
                try
                {
                    await Windows.ApplicationModel.FullTrustProcessLauncher.LaunchFullTrustProcessForCurrentAppAsync("Agent");
                    Log.Information("FullTrustProcessLauncher (GroupId: 'Agent') completed successfully.");
                }
                catch (Exception exGroup)
                {
                    Log.Warning(exGroup, "FullTrustProcessLauncher with GroupId 'Agent' returned 0x{HR:X8}: {Message}. Trying default...",
                        exGroup.HResult, exGroup.Message);
                    await Windows.ApplicationModel.FullTrustProcessLauncher.LaunchFullTrustProcessForCurrentAppAsync();
                    Log.Information("Default FullTrustProcessLauncher completed successfully.");
                }
            }
            catch (Exception ex)
            {
                failureDetail = $"FullTrustProcessLauncher (0x{ex.HResult:X8}): {ex.Message}";
                Log.Warning(ex, "FullTrustProcessLauncher not applicable for FullTrustApplication: {Message}. Proceeding to direct process activation.", ex.Message);
            }
        }

        // 3. If pipe not yet connected, activate executable directly
        if (!await _agentClient.EnsureConnectedAsync(300, ct))
        {
            activationMethod = "Process.Start";
            var candidates = new List<string>
            {
                Path.Combine(AppContext.BaseDirectory, "Nova.Agent.exe"),
                Path.Combine(Directory.GetCurrentDirectory(), "src/managed/Nova.Agent/bin/Release/net10.0/win-x64/Nova.Agent.exe"),
                Path.Combine(Directory.GetCurrentDirectory(), "src/managed/Nova.Agent/bin/Release/net10.0/Nova.Agent.exe"),
                Path.Combine(Directory.GetCurrentDirectory(), "src/managed/Nova.Agent/bin/Debug/net10.0/Nova.Agent.exe")
            };

            var curDir = new DirectoryInfo(AppContext.BaseDirectory);
            while (curDir != null)
            {
                candidates.Add(Path.Combine(curDir.FullName, "src", "managed", "Nova.Agent", "bin", "Release", "net10.0", "win-x64", "Nova.Agent.exe"));
                candidates.Add(Path.Combine(curDir.FullName, "src", "managed", "Nova.Agent", "bin", "Release", "net10.0", "Nova.Agent.exe"));
                curDir = curDir.Parent;
            }

            var exePath = candidates.FirstOrDefault(File.Exists);
            Log.Information("Direct activation candidate: {Path}", exePath ?? "None");

            if (exePath != null)
            {
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = exePath,
                        Arguments = "--background",
                        WorkingDirectory = Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    };
                    var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
                    proc.OutputDataReceived += (_, e) =>
                    {
                        if (!string.IsNullOrEmpty(e.Data))
                            Log.Information("[Nova.Agent stdout] {Data}", e.Data);
                    };
                    proc.ErrorDataReceived += (_, e) =>
                    {
                        if (!string.IsNullOrEmpty(e.Data))
                            Log.Error("[Nova.Agent stderr] {Data}", e.Data);
                    };
                    proc.Exited += (_, _) =>
                    {
                        Log.Warning("[Nova.Agent] Process exited with ExitCode {Code}", proc.ExitCode);
                    };

                    if (proc.Start())
                    {
                        proc.BeginOutputReadLine();
                        proc.BeginErrorReadLine();
                        Log.Information("Started Nova.Agent process directly. PID: {Pid}", proc.Id);
                    }
                    else
                    {
                        failureDetail = "Process.Start returned false.";
                    }
                }
                catch (Exception ex)
                {
                    failureDetail = $"Process.Start failed: {ex.GetType().Name} (0x{ex.HResult:X8}): {ex.Message}";
                    Log.Error(ex, "Failed to start Nova.Agent process directly: {Message}", ex.Message);
                }
            }
            else
            {
                failureDetail = $"Could not locate Nova.Agent.exe across {candidates.Count} candidate paths.";
            }
        }

        // 4. Poll connection to named pipe with fast interval (2.5 seconds total, 75ms interval)
        var sw = Stopwatch.StartNew();
        for (int attempt = 1; attempt <= 35; attempt++)
        {
            await Task.Delay(75, ct);
            if (await _agentClient.EnsureConnectedAsync(150, ct))
            {
                Log.Information("Successfully connected to NOVA Agent named pipe via {Method} in {ElapsedMs}ms (attempt {Attempt})",
                    activationMethod, sw.ElapsedMilliseconds, attempt);
                return Result.Ok();
            }
        }

        var errorMsg = $"Could not start or connect to NOVA Agent background supervisor after {sw.ElapsedMilliseconds}ms (Method: {activationMethod}). {(failureDetail != null ? $"Details: {failureDetail}" : "Agent did not open IPC pipe.")}";
        Log.Error(errorMsg);
        return Result.Fail(NovaErrorCode.AgentNotRunning, errorMsg);
    }
}
