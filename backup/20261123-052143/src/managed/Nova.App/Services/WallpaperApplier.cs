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
    Task<Result> ApplyAsync(int wallpaperId, string? targetMonitor = null);
    Task<Result> StopAsync(string? targetMonitor = null);
}

public sealed class WallpaperApplier : IWallpaperApplier
{
    private readonly WallpaperRepository _repository;
    private readonly IDesktopWallpaperService _desktopWallpaperService;
    private readonly IAgentClient _agentClient;

    public WallpaperApplier(
        WallpaperRepository repository,
        IDesktopWallpaperService desktopWallpaperService,
        IAgentClient agentClient)
    {
        _repository = repository;
        _desktopWallpaperService = desktopWallpaperService;
        _agentClient = agentClient;
    }

    public async Task<Result> ApplyAsync(int wallpaperId, string? targetMonitor = null)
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

        if (wp.Kind == WallpaperKind.Image)
        {
            // If there is an active live wallpaper session, stop it first
            try
            {
                if (await _agentClient.EnsureConnectedAsync(300))
                {
                    await _agentClient.SendStopWallpaperAsync(new StopWallpaperMessage(new[] { monitorKey }));
                }
            }
            catch { }

            var setRes = _desktopWallpaperService.SetWallpaper(monitorKey, resolvedPath);
            if (setRes.IsFailure)
            {
                Log.Error("Failed to apply static wallpaper: {Error}", setRes.Error);
                return Result.Fail(setRes.Error);
            }

            _repository.RecordApplied(wp.Id, monitorKey);
            Log.Information("Successfully applied static wallpaper '{Title}' to {Monitor}", wp.Title, monitorKey);
            return Result.Ok();
        }

        // Live Dynamic Engine (Video, Animated/GIF, Interactive/Web, Model)
        var agentReady = await EnsureAgentRunningAsync();
        if (!agentReady)
        {
            return Result.Fail(NovaErrorCode.AttachFailed, "Could not start or connect to NOVA Agent background supervisor.");
        }

        var msg = new SetWallpaperMessage(wp.Uid, new[] { monitorKey }, "single");
        var sent = await _agentClient.SendSetWallpaperAsync(msg);
        if (!sent)
        {
            Log.Error("Agent failed to start wallpaper session for '{Title}'", wp.Title);
            return Result.Fail(NovaErrorCode.AttachFailed, $"Failed to launch wallpaper renderer for '{wp.Title}'. Check logs for details.");
        }

        _repository.RecordApplied(wp.Id, monitorKey);
        Log.Information("Successfully applied dynamic wallpaper '{Title}' via Agent to {Monitor}", wp.Title, monitorKey);
        return Result.Ok();
    }

    public async Task<Result> StopAsync(string? targetMonitor = null)
    {
        var monitors = _desktopWallpaperService.GetMonitors();
        var monitorKey = targetMonitor ?? monitors.FirstOrDefault()?.DevicePath ?? @"\\.\DISPLAY1";

        try
        {
            if (await _agentClient.EnsureConnectedAsync(500))
            {
                var stopSent = await _agentClient.SendStopWallpaperAsync(new StopWallpaperMessage(new[] { monitorKey }));
                Log.Information("Sent stop wallpaper to Agent: {Success}", stopSent);
            }
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Failed to send stop wallpaper message: {Message}", ex.Message);
        }

        // Clear active monitor assignment in repository
        _repository.ClearAssignment(monitorKey);
        return Result.Ok();
    }

    private async Task<bool> EnsureAgentRunningAsync()
    {
        if (await _agentClient.EnsureConnectedAsync(500)) return true;

        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Nova.Agent.exe"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src/managed/Nova.Agent/bin/Release/net10.0/Nova.Agent.exe")),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src/managed/Nova.Agent/bin/Debug/net10.0/Nova.Agent.exe")),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Nova.Agent/bin/Release/net10.0/Nova.Agent.exe")),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Nova.Agent/bin/Debug/net10.0/Nova.Agent.exe")),
            Path.Combine(Directory.GetCurrentDirectory(), "src/managed/Nova.Agent/bin/Release/net10.0/Nova.Agent.exe"),
            Path.Combine(Directory.GetCurrentDirectory(), "src/managed/Nova.Agent/bin/Debug/net10.0/Nova.Agent.exe")
        };

        var exePath = candidates.FirstOrDefault(File.Exists);
        if (exePath != null)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    WorkingDirectory = Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                Process.Start(psi);

                // Wait up to 3 seconds with polling
                for (int i = 0; i < 15; i++)
                {
                    await Task.Delay(200);
                    if (await _agentClient.EnsureConnectedAsync(300))
                    {
                        Log.Information("Successfully connected to Nova.Agent on attempt {Attempt}", i + 1);
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to launch Nova.Agent: {Message}", ex.Message);
            }
        }

        return await _agentClient.EnsureConnectedAsync(500);
    }
}
