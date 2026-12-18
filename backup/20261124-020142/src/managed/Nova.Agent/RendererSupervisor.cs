// Nova.Agent – Native Renderer Session Supervisor
// Blueprint: Section 5.3 – Process architecture, Section 14 – IPC, T-10 – Crash recovery budget

using System.Diagnostics;
using System.IO.Pipes;
using Nova.Contracts;
using Nova.Core;
using Serilog;

namespace Nova.Agent;

public sealed class RendererSupervisor : IAsyncDisposable
{
    private readonly Dictionary<string, SupervisedSession> _sessions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _lock = new();
    private readonly string _rendererExePath;
    private readonly CancellationTokenSource _cts = new();

    public event Action<string, string, string?>? SessionStateChanged; // sessionId, state, errorCode
    public event Action<string, string>? PosterFallbackTriggered;      // sessionId, monitorKey

    public RendererSupervisor(string? rendererExePath = null)
    {
        _rendererExePath = rendererExePath ?? FindDefaultRendererExecutable();
    }

    public static string FindDefaultRendererExecutable()
    {
        // 1. Same directory as Agent
        var localPath = Path.Combine(AppContext.BaseDirectory, "nova-renderer.exe");
        if (File.Exists(localPath)) return localPath;

        // 2. Native CMake build directory in developer workspace (Release first, then Debug)
        var relPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../build/native/Release/nova-renderer.exe"));
        if (File.Exists(relPath)) return relPath;

        var altRelPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../build/native/Release/nova-renderer.exe"));
        if (File.Exists(altRelPath)) return altRelPath;

        var devPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../build/native/Debug/nova-renderer.exe"));
        if (File.Exists(devPath)) return devPath;

        var altDevPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../build/native/Debug/nova-renderer.exe"));
        if (File.Exists(altDevPath)) return altDevPath;

        return localPath; // Fallback to local
    }

    public async Task<Result<SupervisedSession>> StartSessionAsync(
        string sessionId,
        string monitorKey,
        string wallpaperPath,
        string engineId = "video",
        RenderBudgetDto? initialBudget = null,
        bool windowed = false,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
            return Result<SupervisedSession>.Fail(NovaErrorCode.InternalError, "Session ID cannot be empty.");
        if (string.IsNullOrWhiteSpace(wallpaperPath))
            return Result<SupervisedSession>.Fail(NovaErrorCode.FileNotFound, "Wallpaper path cannot be empty.");

        SupervisedSession session;
        lock (_lock)
        {
            if (_sessions.TryGetValue(sessionId, out var existing))
            {
                if (existing.State is "Running" or "Starting")
                    return Result<SupervisedSession>.Ok(existing);
            }

            session = new SupervisedSession
            {
                SessionId = sessionId,
                MonitorKey = monitorKey,
                WallpaperPath = wallpaperPath,
                EngineId = engineId,
                IsWindowed = windowed,
                CurrentBudget = initialBudget ?? new RenderBudgetDto(1, 60, 1.0, false, false, Array.Empty<string>()),
                State = "Starting"
            };
            _sessions[sessionId] = session;
        }

        try
        {
            await LaunchRendererProcessAsync(session, ct);
            return Result<SupervisedSession>.Ok(session);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to launch renderer session {SessionId}: {Message}", sessionId, ex.Message);
            session.State = "Failed";
            SessionStateChanged?.Invoke(sessionId, "Failed", "LAUNCH_FAILED");
            return Result<SupervisedSession>.Fail(NovaErrorCode.AttachFailed, $"Failed to launch renderer: {ex.Message}");
        }
    }

    private async Task LaunchRendererProcessAsync(SupervisedSession session, CancellationToken ct)
    {
        var pipeName = $"nova-renderer-{session.SessionId}";

        // 1. Create named pipe server for the session control
        var pipeServer = new NamedPipeServerStream(
            pipeName,
            PipeDirection.InOut,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous);

        session.PipeServer = pipeServer;

        // 2. Launch nova-renderer.exe
        var windowedArg = session.IsWindowed ? " --windowed" : "";
        var startInfo = new ProcessStartInfo
        {
            FileName = _rendererExePath,
            Arguments = $"--session \"{session.SessionId}\" --pipe \"{pipeName}\" --kind \"{session.EngineId}\" --monitor \"{session.MonitorKey}\" --wallpaper \"{session.WallpaperPath}\"{windowedArg}",
            UseShellExecute = false,
            CreateNoWindow = !session.IsWindowed
        };

        Log.Information("Supervisor launching renderer: {Exe} {Args}", _rendererExePath, startInfo.Arguments);

        var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        process.Exited += (_, _) => OnRendererProcessExited(session);

        if (!File.Exists(_rendererExePath))
        {
            throw new FileNotFoundException($"nova-renderer executable not found at {_rendererExePath}");
        }

        if (!process.Start())
        {
            pipeServer.Dispose();
            throw new InvalidOperationException("Failed to start nova-renderer process.");
        }

        session.Process = process;

        // 3. Wait for renderer to connect to pipe
        using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        connectCts.CancelAfter(TimeSpan.FromSeconds(5));

        try
        {
            await pipeServer.WaitForConnectionAsync(connectCts.Token);
            Log.Information("Renderer connected to session pipe {Pipe}", pipeName);
        }
        catch (Exception ex)
        {
            pipeServer.Dispose();
            try { process.Kill(); } catch { }
            throw new TimeoutException($"Renderer failed to connect to control pipe within 5s: {ex.Message}");
        }

        // 4. Perform Hello handshake
        var helloMsg = await IpcFraming.ReadMessageAsync(pipeServer, ct);
        if (helloMsg == null || helloMsg.Type != HelloMessage.Type)
        {
            throw new InvalidOperationException($"Expected Hello message from renderer, received: {helloMsg?.Type ?? "null"}");
        }

        // Validate contract version
        if (helloMsg.Version < 1)
        {
            throw new InvalidOperationException($"Unsupported contract version: {helloMsg.Version}");
        }

        // Send Ack
        await IpcFraming.SendMessageAsync(pipeServer, new MessageEnvelope
        {
            ReplyTo = helloMsg.Id,
            Type = "Ack"
        }, ct);

        // 5. Send Load message
        var loadMsg = new MessageEnvelope
        {
            Type = LoadMessage.Type,
            Body = new LoadMessage(
                session.SessionId,
                session.WallpaperPath,
                session.EngineId,
                "{}",
                session.CurrentBudget)
        };
        await IpcFraming.SendMessageAsync(pipeServer, loadMsg, ct);

        // FIX: Do NOT mark session as "Running" here. Wait for FirstFrame confirmation
        // from the renderer. This prevents false success messages in the UI when video
        // decoding fails but the session was optimistically reported as Running.
        session.State = "WaitingFirstFrame";
        SessionStateChanged?.Invoke(session.SessionId, "WaitingFirstFrame", null);

        // 6. Start background pipe communication loop
        _ = RunSessionPipeLoopAsync(session, pipeServer, _cts.Token);
    }

    private async Task RunSessionPipeLoopAsync(SupervisedSession session, NamedPipeServerStream pipe, CancellationToken ct)
    {
        try
        {
            // FIX: Bounded timeout for first frame. If the renderer doesn't produce a first
            // frame within 15 seconds, the session is marked Failed. This prevents false
            // success where the renderer is running but never actually decodes a frame.
            var firstFrameDeadline = DateTimeOffset.UtcNow.AddSeconds(15);

            while (pipe.IsConnected && !ct.IsCancellationRequested)
            {
                // Check first-frame timeout
                if (!session.FirstFrameRendered && DateTimeOffset.UtcNow > firstFrameDeadline)
                {
                    Log.Error("Session {SessionId} did not produce a first frame within 15 seconds. Marking Failed.", session.SessionId);
                    session.State = "Failed";
                    SessionStateChanged?.Invoke(session.SessionId, "Failed", "FIRST_FRAME_TIMEOUT");
                    // Kill the renderer to avoid orphaned processes
                    if (session.Process != null && !session.Process.HasExited)
                    {
                        try { session.Process.Kill(); } catch { }
                    }
                    break;
                }

                var msg = await IpcFraming.ReadMessageAsync(pipe, ct);
                if (msg == null) break;

                switch (msg.Type)
                {
                    case HeartbeatMessage.Type:
                        session.LastHeartbeat = DateTimeOffset.UtcNow;
                        break;

                    case FirstFrameMessage.Type:
                        session.FirstFrameRendered = true;
                        session.State = "Running";
                        Log.Information("Session {SessionId} rendered its first frame — now Running", session.SessionId);
                        SessionStateChanged?.Invoke(session.SessionId, "Running", null);
                        break;

                    case TelemetryMessage.Type:
                        // Telemetry update recorded
                        break;
                }
            }
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            Log.Debug(ex, "Session {SessionId} pipe loop ended: {Message}", session.SessionId, ex.Message);
        }
    }

    private void OnRendererProcessExited(SupervisedSession session)
    {
        if (session.IntentionallyStopping)
        {
            session.State = "Stopped";
            SessionStateChanged?.Invoke(session.SessionId, "Stopped", null);
            return;
        }

        var now = DateTimeOffset.UtcNow;
        session.CrashTimestamps.Add(now);

        // Prune crashes older than 60 seconds (Blueprint sliding window)
        session.CrashTimestamps.RemoveAll(t => (now - t).TotalSeconds > 60);

        Log.Warning("Session {SessionId} crashed! Recent crashes in 60s: {Count}",
            session.SessionId, session.CrashTimestamps.Count);

        // Max 3 crashes per 60 seconds (Blueprint Section 5.3 & 6.5)
        if (session.CrashTimestamps.Count <= 3)
        {
            session.State = "Recovering";
            SessionStateChanged?.Invoke(session.SessionId, "Recovering", "PROCESS_CRASHED");

            Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(1000); // 1-second backoff
                    await LaunchRendererProcessAsync(session, _cts.Token);
                    Log.Information("Session {SessionId} successfully recovered after crash", session.SessionId);
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "Failed to auto-recover session {SessionId}: {Message}", session.SessionId, ex.Message);
                }
            });
        }
        else
        {
            // Crash budget exhausted -> Fallback to poster frame
            Log.Error("Session {SessionId} exceeded crash-restart budget (>3 crashes in 60s). Triggering poster fallback.",
                session.SessionId);

            session.State = "Failed";
            SessionStateChanged?.Invoke(session.SessionId, "Failed", "CRASH_LIMIT_EXCEEDED");
            PosterFallbackTriggered?.Invoke(session.SessionId, session.MonitorKey);
        }
    }

    public async Task PauseSessionAsync(string sessionId, CancellationToken ct = default)
    {
        SupervisedSession? session;
        lock (_lock)
        {
            _sessions.TryGetValue(sessionId, out session);
        }

        if (session != null && session.PipeServer != null && session.PipeServer.IsConnected)
        {
            await IpcFraming.SendMessageAsync(session.PipeServer, new MessageEnvelope { Type = PauseMessage.Type }, ct);
            session.State = "Paused";
            SessionStateChanged?.Invoke(sessionId, "Paused", null);
        }
    }

    public async Task ResumeSessionAsync(string sessionId, CancellationToken ct = default)
    {
        SupervisedSession? session;
        lock (_lock)
        {
            _sessions.TryGetValue(sessionId, out session);
        }

        if (session != null && session.PipeServer != null && session.PipeServer.IsConnected)
        {
            await IpcFraming.SendMessageAsync(session.PipeServer, new MessageEnvelope { Type = ResumeMessage.Type }, ct);
            session.State = "Running";
            SessionStateChanged?.Invoke(sessionId, "Running", null);
        }
    }

    public async Task SetBudgetAsync(string sessionId, RenderBudgetDto budget, CancellationToken ct = default)
    {
        SupervisedSession? session;
        lock (_lock)
        {
            _sessions.TryGetValue(sessionId, out session);
        }

        if (session != null && session.PipeServer != null && session.PipeServer.IsConnected)
        {
            session.CurrentBudget = budget;
            await IpcFraming.SendMessageAsync(session.PipeServer, new MessageEnvelope
            {
                Type = SetBudgetMessage.Type,
                Body = budget
            }, ct);
        }
    }

    public async Task StopSessionAsync(string sessionId, CancellationToken ct = default)
    {
        SupervisedSession? session;
        lock (_lock)
        {
            _sessions.TryGetValue(sessionId, out session);
        }

        if (session == null) return;

        session.IntentionallyStopping = true;

        if (session.PipeServer != null && session.PipeServer.IsConnected)
        {
            try
            {
                await IpcFraming.SendMessageAsync(session.PipeServer, new MessageEnvelope { Type = ShutdownMessage.Type }, ct);
            }
            catch { }
        }

        if (session.Process != null && !session.Process.HasExited)
        {
            try
            {
                if (!session.Process.WaitForExit(2000))
                {
                    session.Process.Kill();
                }
            }
            catch { }
        }

        session.PipeServer?.Dispose();
        session.State = "Stopped";
        SessionStateChanged?.Invoke(sessionId, "Stopped", null);
    }

    public SupervisedSession? GetSession(string sessionId)
    {
        lock (_lock)
        {
            return _sessions.TryGetValue(sessionId, out var s) ? s : null;
        }
    }

    public async Task<bool> WaitForFirstFrameAsync(string sessionId, TimeSpan timeout, CancellationToken ct = default)
    {
        var deadline = DateTimeOffset.UtcNow + timeout;
        while (DateTimeOffset.UtcNow < deadline && !ct.IsCancellationRequested)
        {
            SupervisedSession? session;
            lock (_lock)
            {
                _sessions.TryGetValue(sessionId, out session);
            }

            if (session == null || session.State is "Failed" or "Stopped")
            {
                return false;
            }

            if (session.Process != null && session.Process.HasExited)
            {
                return false;
            }

            if (session.FirstFrameRendered)
            {
                return true;
            }

            await Task.Delay(100, ct);
        }

        return false;
    }

    public IReadOnlyList<SupervisedSession> GetAllSessions()
    {
        lock (_lock)
        {
            return _sessions.Values.ToList();
        }
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();

        List<SupervisedSession> active;
        lock (_lock)
        {
            active = _sessions.Values.ToList();
        }

        foreach (var session in active)
        {
            await StopSessionAsync(session.SessionId);
        }

        _cts.Dispose();
    }
}

public sealed class SupervisedSession
{
    public required string SessionId { get; init; }
    public required string MonitorKey { get; init; }
    public required string WallpaperPath { get; set; }
    public string EngineId { get; set; } = "video";
    public bool IsWindowed { get; init; }
    public string State { get; set; } = "Starting";
    public RenderBudgetDto CurrentBudget { get; set; } = new(1, 60, 1.0, false, false, Array.Empty<string>());
    public Process? Process { get; set; }
    public NamedPipeServerStream? PipeServer { get; set; }
    public DateTimeOffset LastHeartbeat { get; set; } = DateTimeOffset.UtcNow;
    public bool FirstFrameRendered { get; set; }
    public bool IntentionallyStopping { get; set; }
    public List<DateTimeOffset> CrashTimestamps { get; } = new();
}
