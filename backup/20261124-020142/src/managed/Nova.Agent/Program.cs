// Nova.Agent – Headless supervisor, power policy, tray integration and IPC server
// Blueprint: ADR-1 – Nova.Agent is the resident background process
// Blueprint: Section 5.3 – Process architecture, Section 8 – Adaptive power engine, Section 14 – IPC

using Nova.Contracts;
using Nova.Core.Power;
using Nova.Library.Database;
using Nova.Power;
using Serilog;

namespace Nova.Agent;

public static class Program
{
    private static readonly CancellationTokenSource Cts = new();
    private static PowerManager? _powerManager;
    private static DatabaseManager? _dbManager;
    private static WallpaperRepository? _repository;
    private static AgentIpcServer? _ipcServer;
    private static RendererSupervisor? _supervisor;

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

            // 4. Start Power/Fullscreen background monitor task
            _ = RunPowerMonitoringLoopAsync(_powerManager, Cts.Token);

            // 5. Start Named Pipe Server
            _ipcServer = new AgentIpcServer();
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

            _ipcServer.OnSetWallpaper = async (msg) =>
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
                    return false;
                }

                wallpaperPath = Nova.Core.Desktop.DesktopWallpaperService.ResolvePath(wallpaperPath);
                if (!File.Exists(wallpaperPath))
                {
                    Log.Warning("Wallpaper media file does not exist on disk at {Path} for UID {Uid}", wallpaperPath, msg.WallpaperUid);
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
                    var res = await _supervisor.StartSessionAsync(sessionId, monitorKey, wallpaperPath, engineId, budget, false, Cts.Token);
                    if (res.IsFailure) return false;

                    // FIX FALSE SUCCESS: Wait for the renderer to actually present its first frame
                    // before acknowledging success to the App. If the renderer crashes or fails to decode,
                    // we report failure to the App so the user sees an Error InfoBar instead of a false success!
                    var firstFrameConfirmed = await _supervisor.WaitForFirstFrameAsync(sessionId, TimeSpan.FromSeconds(8), Cts.Token);
                    if (!firstFrameConfirmed)
                    {
                        Log.Error("Session {SessionId} failed to present first frame within 8s timeout. Aborting SetWallpaper.", sessionId);
                        await _supervisor.StopSessionAsync(sessionId, Cts.Token);
                        return false;
                    }
                }

                return true;
            };

            _ipcServer.OnStopWallpaper = async (msg) =>
            {
                foreach (var monitorKey in msg.MonitorKeys)
                {
                    var sessionId = $"session-{monitorKey.Replace('\\', '_').Replace('/', '_')}";
                    await _supervisor.StopSessionAsync(sessionId, Cts.Token);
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
