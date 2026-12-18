// Nova.Agent – Headless supervisor, power policy, tray integration and IPC server
// Blueprint: ADR-1 – Nova.Agent is the resident background process
// Blueprint: Section 5.3 – Process architecture, Section 8 – Adaptive power engine, Section 14 – IPC

using Nova.Contracts;
using Nova.Core.Power;
using Nova.Library.Database;
using Nova.Library.Services;
using Nova.Power;
using Serilog;

namespace Nova.Agent;

[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public static class Program
{
    private static readonly CancellationTokenSource Cts = new();
    private static PowerManager? _powerManager;
    private static ForegroundAppDetector? _foregroundDetector;
    private static DatabaseManager? _dbManager;
    private static WallpaperRepository? _repository;
    private static PlaylistService? _playlistService;
    private static readonly Dictionary<string, MonitorPlaylistState> _activeMonitorPlaylists = new(StringComparer.OrdinalIgnoreCase);
    private static AgentIpcServer? _ipcServer;
    private static RendererSupervisor? _supervisor;
    private static readonly SemaphoreSlim ApplyGate = new(1, 1);

    public static async Task<int> Main(string[] args)
    {
        ConfigureLogging();

        // Enforce single instance per user session
        var mutexName = $@"Global\NOVA_Agent_SingleInstance_{Environment.UserName}";
        using var mutex = new Mutex(true, mutexName, out var isOnlyInstance);
        if (!isOnlyInstance)
        {
            Log.Information("Another instance of NOVA Agent is already running on this session. Exiting.");
            return 0;
        }

        Log.Information("NOVA Agent starting up on user session {User}", Environment.UserName);

        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            Log.Information("Shutdown requested via CancelKeyPress");
            Cts.Cancel();
        };

        try
        {
            // 1. Initialize database and repository
            var dbPath = DatabaseManager.GetDefaultDatabasePath();
            _dbManager = new DatabaseManager(dbPath);
            var dbInitResult = _dbManager.Initialize();
            if (dbInitResult.IsFailure)
            {
                Log.Error("Database init failed: {Error}", dbInitResult.Error);
            }
            else
            {
                Log.Information("Database initialized successfully at {Path}", dbPath);
                _repository = new WallpaperRepository(_dbManager);
                _playlistService = new PlaylistService(_dbManager);
            }

            // 2. Initialize Supervisor
            _supervisor = new RendererSupervisor();
            _supervisor.PosterFallbackTriggered += OnPosterFallback;
            _supervisor.SessionStateChanged += OnSessionStateChanged;
            Log.Information("RendererSupervisor initialized");

            // 3. Initialize PowerManager
            _powerManager = new PowerManager();
            _powerManager.ProfileChanged += OnProfileChanged;
            Log.Information("PowerManager initialized");

            // 4. Initialize ForegroundAppDetector with WinEvent hook
            _foregroundDetector = new ForegroundAppDetector();
            _foregroundDetector.ForegroundStateChanged += (busyMap, procName) =>
            {
                _powerManager?.UpdateInputs(inputs =>
                {
                    var updated = new Dictionary<string, bool>(inputs.ForegroundBusy, StringComparer.OrdinalIgnoreCase);
                    foreach (var (k, v) in busyMap)
                    {
                        updated[k] = v;
                    }
                    return inputs with { ForegroundBusy = updated, ActiveForegroundProcessName = procName };
                });
            };
            Log.Information("ForegroundAppDetector initialized with WinEvent hook, active process tracking and 250ms debounce");

            // 5. Start Power/Fullscreen background monitor task
            _ = RunPowerMonitoringLoopAsync(_powerManager, Cts.Token);

            // 6. Start Playlist Scheduler background monitor task
            if (_playlistService != null)
            {
                _ = RunPlaylistSchedulerLoopAsync(_playlistService, _repository, _supervisor, Cts.Token);
                Log.Information("PlaylistScheduler background monitor task started");
            }

            // 6. Start Named Pipe Server
            _ipcServer = new AgentIpcServer();
            _ipcServer.OnSetAutoPauseMode = (mode) =>
            {
                Log.Information("Setting AutoPauseMode to {Mode}", mode);
                if (_foregroundDetector != null)
                {
                    _foregroundDetector.AutoPauseMode = mode;
                }
                _powerManager?.UpdateInputs(i => i with { AutoPauseMode = mode });
            };
            _ipcServer.OnGetStatus = () =>
            {
                var sessions = _supervisor.GetAllSessions().Select(s => new MonitorSessionStatus(
                    s.MonitorKey,
                    s.WallpaperPath,
                    s.State,
                    _powerManager.GetProfileForMonitor(s.MonitorKey).ToString()
                )).ToList();

                var currentInputs = _powerManager.CurrentInputs;
                return new StatusSnapshot(
                    sessions,
                    "Balanced",
                    currentInputs.OnBattery,
                    currentInputs.BatteryPct);
            };

            _ipcServer.OnManualPause = (paused) =>
            {
                _powerManager.UpdateInputs(i => i with { ManualPause = paused });
            };

            _ipcServer.OnSetWallpaperResult = async (msg) =>
            {
                using var gateTimeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                using var linkedGateCts = CancellationTokenSource.CreateLinkedTokenSource(Cts.Token, gateTimeoutCts.Token);
                try
                {
                    await ApplyGate.WaitAsync(linkedGateCts.Token);
                }
                catch (OperationCanceledException)
                {
                    Log.Warning("ApplyGate.WaitAsync timed out after 20s for UID {Uid}", msg.WallpaperUid);
                    return IpcResult.Fail("ApplyGateTimeout", "Agent is busy applying another wallpaper.");
                }

                try
                {
                    Log.Information("Received SetWallpaper request for UID {Uid} on monitors {Monitors}",
                        msg.WallpaperUid, string.Join(", ", msg.MonitorKeys));

                    string wallpaperPath = "";
                    string engineId = "video";

                    if (_repository != null)
                    {
                        var wp = _repository.GetByUid(msg.WallpaperUid);
                        if (wp != null)
                        {
                            if (wp.PrimaryFile != null)
                            {
                                wallpaperPath = wp.PrimaryFile.RelPath;
                            }
                            engineId = wp.EngineId;
                        }
                    }

                    if (string.IsNullOrEmpty(wallpaperPath))
                    {
                        Log.Warning("Could not resolve local path for wallpaper UID {Uid}", msg.WallpaperUid);
                        return IpcResult.Fail("FileNotFound", $"Could not resolve local path for wallpaper UID {msg.WallpaperUid}");
                    }

                    wallpaperPath = Nova.Core.Desktop.DesktopWallpaperService.ResolvePath(wallpaperPath);
                    if (!File.Exists(wallpaperPath))
                    {
                        Log.Warning("Wallpaper media file does not exist on disk at {Path} for UID {Uid}", wallpaperPath, msg.WallpaperUid);
                        return IpcResult.Fail("FileNotFound", $"Media file not found on disk: {Path.GetFileName(wallpaperPath)}");
                    }

                    foreach (var monitorKey in msg.MonitorKeys)
                    {
                        // For static image wallpapers, stop any active live renderer so desktop wallpaper shows cleanly
                        if (engineId is "static" or "image")
                        {
                            var activeSessions = _supervisor.GetAllSessions()
                                .Where(s => string.Equals(s.MonitorKey, monitorKey, StringComparison.OrdinalIgnoreCase))
                                .ToList();
                            foreach (var s in activeSessions)
                            {
                                await _supervisor.StopSessionAsync(s.SessionId, Cts.Token);
                            }
                            continue;
                        }

                        var budget = new RenderBudgetDto(1, 30, 1.0, false, false, Array.Empty<string>());
                        var res = await _supervisor.ReplaceSessionAsync(monitorKey, wallpaperPath, engineId, budget, false, Cts.Token);
                        if (res.IsFailure)
                        {
                            Log.Error("ReplaceSessionAsync failed for monitor {Monitor}: [{Code}] {Error}",
                                monitorKey, res.Error.Code, res.Error.Message);
                            return IpcResult.Fail(res.Error.Code.ToString(), res.Error.Message);
                        }
                    }

                    return IpcResult.Ok();
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "Unexpected exception in OnSetWallpaperResult for UID {Uid}: {Message}", msg.WallpaperUid, ex.Message);
                    return IpcResult.Fail("InternalError", $"Internal Agent error: {ex.Message}");
                }
                finally
                {
                    ApplyGate.Release();
                }
            };

            _ipcServer.OnStopWallpaper = async (msg) =>
            {
                await ApplyGate.WaitAsync(Cts.Token);
                try
                {
                    foreach (var monitorKey in msg.MonitorKeys)
                    {
                        lock (_activeMonitorPlaylists)
                        {
                            _activeMonitorPlaylists.Remove(monitorKey);
                        }
                        var activeSessions = _supervisor.GetAllSessions()
                            .Where(s => string.Equals(s.MonitorKey, monitorKey, StringComparison.OrdinalIgnoreCase))
                            .ToList();
                        foreach (var s in activeSessions)
                        {
                            await _supervisor.StopSessionAsync(s.SessionId, Cts.Token);
                        }
                    }
                    return true;
                }
                finally
                {
                    ApplyGate.Release();
                }
            };

            _ipcServer.OnSetPlaylist = async (msg) =>
            {
                Log.Information("Received SetPlaylist request for PlaylistId {Id} on monitors {Monitors}",
                    msg.PlaylistId, string.Join(", ", msg.MonitorKeys));

                if (_playlistService == null || _repository == null) return false;

                var playlistRes = _playlistService.GetPlaylist(msg.PlaylistId);
                if (playlistRes.IsFailure || playlistRes.Value.Items.Count == 0)
                {
                    Log.Warning("Playlist {Id} not found or empty", msg.PlaylistId);
                    return false;
                }

                var playlist = playlistRes.Value;
                var firstItem = playlist.Items[0];
                var wp = _repository.GetById(firstItem.WallpaperId);
                if (wp == null || wp.PrimaryFile == null)
                {
                    Log.Warning("First wallpaper {WpId} in playlist {Id} has no file", firstItem.WallpaperId, playlist.Id);
                    return false;
                }

                var path = Nova.Core.Desktop.DesktopWallpaperService.ResolvePath(wp.PrimaryFile.RelPath);
                if (!File.Exists(path))
                {
                    Log.Warning("Wallpaper file {Path} does not exist", path);
                    return false;
                }

                foreach (var monitorKey in msg.MonitorKeys)
                {
                    var sessionId = $"session-{monitorKey.Replace('\\', '_').Replace('/', '_')}";
                    var existing = _supervisor.GetSession(sessionId);
                    if (existing != null && existing.State is not ("Stopped" or "Failed"))
                    {
                        await _supervisor.StopSessionAsync(sessionId, Cts.Token);
                    }

                    var budget = new RenderBudgetDto(1, 30, 1.0, false, false, Array.Empty<string>());
                    var res = await _supervisor.StartSessionAsync(sessionId, monitorKey, path, wp.EngineId, budget, false, Cts.Token);
                    if (res.IsSuccess)
                    {
                        lock (_activeMonitorPlaylists)
                        {
                            _activeMonitorPlaylists[monitorKey] = new MonitorPlaylistState(
                                monitorKey,
                                playlist.Id,
                                firstItem.WallpaperId,
                                DateTime.UtcNow);
                        }
                    }
                    else
                    {
                        return false;
                    }
                }

                return true;
            };

            _ipcServer.Start();
            Log.Information("Agent IPC Server started on pipe {Pipe}", IpcFraming.GetUserPipeName());

            // Wait until cancellation
            await Task.Delay(Timeout.Infinite, Cts.Token);
            return 0;
        }
        catch (OperationCanceledException)
        {
            Log.Information("Agent stopped gracefully");
            return 0;
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Agent fatal error: {Message}", ex.Message);
            return 1;
        }
        finally
        {
            _foregroundDetector?.Dispose();
            if (_supervisor != null) await _supervisor.DisposeAsync();
            if (_ipcServer != null) await _ipcServer.DisposeAsync();
            _dbManager?.Dispose();
            await Log.CloseAndFlushAsync();
        }
    }

    private static void ConfigureLogging()
    {
        var logFolder = Nova.Core.Diagnostics.LogHelper.GetLogsDirectory();

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .WriteTo.Console()
            .WriteTo.File(
                Path.Combine(logFolder, "nova-agent-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7,
                outputTemplate: "[{Timestamp:yyyy-MM-dd HH:mm:ss.fff} {Level:u3}] [PID:{ProcessId}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
            .Enrich.WithProperty("ProcessId", Environment.ProcessId)
            .CreateLogger();

        Log.Information("NOVA Agent starting up. Directory: {Dir}", AppContext.BaseDirectory);
    }

    private static async Task RunPowerMonitoringLoopAsync(PowerManager powerManager, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var battery = BatteryDetector.QueryStatus();
                bool onBattery = battery?.IsOnBattery ?? false;
                int? batteryPct = battery?.BatteryPercentage;
                bool energySaver = battery?.IsEnergySaverActive ?? false;

                powerManager.UpdateInputs(inputs =>
                {
                    return inputs with
                    {
                        OnBattery = onBattery,
                        BatteryPct = batteryPct ?? 100,
                        EnergySaverActive = energySaver
                    };
                });

                // Periodic heartbeat evaluation in case an OS WinEvent was missed
                _foregroundDetector?.TriggerDebouncedEvaluation();
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Power monitoring sample failed: {Message}", ex.Message);
            }

            try
            {
                await Task.Delay(2000, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private static async Task RunPlaylistSchedulerLoopAsync(
        PlaylistService playlistService,
        WallpaperRepository? repository,
        RendererSupervisor? supervisor,
        CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(5000, ct);

                if (repository == null || supervisor == null) continue;

                List<MonitorPlaylistState> activeStates;
                lock (_activeMonitorPlaylists)
                {
                    activeStates = _activeMonitorPlaylists.Values.ToList();
                }

                foreach (var state in activeStates)
                {
                    var playlistRes = playlistService.GetPlaylist(state.PlaylistId);
                    if (playlistRes.IsFailure) continue;

                    var playlist = playlistRes.Value;
                    var (isDue, nextItem) = WallpaperScheduler.EvaluateMonitorCycle(state, playlist, DateTime.UtcNow);
                    if (isDue && nextItem != null)
                    {
                        var wp = repository.GetById(nextItem.WallpaperId);
                        if (wp != null && wp.PrimaryFile != null)
                        {
                            var path = Nova.Core.Desktop.DesktopWallpaperService.ResolvePath(wp.PrimaryFile.RelPath);
                            if (File.Exists(path))
                            {
                                var sessionId = $"session-{state.MonitorKey.Replace('\\', '_').Replace('/', '_')}";
                                Log.Information("Playlist {Id} cycling on monitor {Mon}: Transitioning to wallpaper {WpId} ({Title})",
                                    state.PlaylistId, state.MonitorKey, wp.Id, wp.Title);

                                await supervisor.StopSessionAsync(sessionId, ct);
                                var budget = new RenderBudgetDto(1, 30, 1.0, false, false, Array.Empty<string>());
                                await supervisor.StartSessionAsync(sessionId, state.MonitorKey, path, wp.EngineId, budget, false, ct);
                            }
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Error in playlist scheduler loop: {Message}", ex.Message);
            }
        }
    }

    private static void OnProfileChanged(string monitor, PowerProfile profile, IReadOnlyList<string> reasons)
    {
        Log.Information("Monitor {Monitor} profile changed to {Profile}. Reasons: {Reasons}",
            monitor, profile, string.Join(", ", reasons));

        if (_supervisor == null) return;

        var sessionId = $"session-{monitor.Replace('\\', '_').Replace('/', '_')}";
        var session = _supervisor.GetSession(sessionId);
        if (session == null) return;

        if (profile == PowerProfile.Suspended)
        {
            _ = _supervisor.PauseSessionAsync(sessionId);
        }
        else
        {
            if (session.State == "Paused")
            {
                _ = _supervisor.ResumeSessionAsync(sessionId);
            }

            int fpsCap = profile switch
            {
                PowerProfile.Performance => 60,
                PowerProfile.Balanced => 60,
                PowerProfile.BalancedLite => 30,
                PowerProfile.Eco => 15,
                _ => 15
            };

            var budget = new RenderBudgetDto(
                session.CurrentBudget.Epoch + 1,
                fpsCap,
                profile == PowerProfile.Eco ? 0.75 : 1.0,
                false,
                false,
                reasons
            );
            _ = _supervisor.SetBudgetAsync(sessionId, budget);
        }
    }

    private static void OnSessionStateChanged(string sessionId, string state, string? errorCode)
    {
        Log.Information("Supervisor session {SessionId} state changed to {State} (Error: {Error})",
            sessionId, state, errorCode ?? "None");
    }

    private static void OnPosterFallback(string sessionId, string monitorKey)
    {
        Log.Warning("Supervisor triggered poster fallback for session {SessionId} on monitor {MonitorKey}",
            sessionId, monitorKey);
    }
}
