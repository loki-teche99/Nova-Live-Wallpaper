// Nova.Agent – Native Renderer Session Supervisor
// Blueprint: Section 5.3 – Process architecture, Section 14 – IPC, T-10 – Crash recovery budget
//
// REAL CALL CHAIN (button -> Agent -> renderer -> first frame):
// 1. [UI] User clicks Apply / Set as Wallpaper (DownloadsViewModel.ApplyDownloadedAsync, LibraryViewModel.ApplyWallpaperAsync, HomeViewModel.ApplyWallpaperAsync).
// 2. [UI] WallpaperApplier.ApplyAsync:
//    - Photo/Image: Stops live video via AgentClient.SendStopWallpaperAsync if Agent connected, then calls IDesktopWallpaper.SetWallpaper + SystemParametersInfo.
//    - Video: Calls EnsureAgentRunningAsync, then sends SetWallpaperMessage(wallpaperUid, monitorKeys) via AgentClient.SendSetWallpaperAsync.
// 3. [Agent] AgentIpcServer receives SetWallpaperMessage -> invokes Program.OnSetWallpaper.
// 4. [Agent] Program.OnSetWallpaper acquires ApplyGate (SemaphoreSlim) to serialize transitions.
//    - Resolves wallpaper media path from WallpaperRepository.
//    - Calls RendererSupervisor.ReplaceSessionAsync to launch NEW session first.
// 5. [Supervisor] RendererSupervisor.LaunchRendererProcessAsync:
//    - Creates unique NamedPipeServerStream ("nova-renderer-{guid}") with MaxAllowedServerInstances.
//    - Launches nova-renderer.exe with args: --session, --pipe, --kind, --monitor, --wallpaper.
//    - Connects to pipe, completes Hello/Ack handshake.
//    - Sets up TaskCompletionSource<FirstFrameResult> (RunContinuationsAsynchronously).
//    - Starts background pipe loop BEFORE sending Load message.
//    - Sends Load message with budget.
// 6. [Renderer] nova-renderer.exe (main.cpp):
//    - Connects to IPC pipe FIRST, sends Hello, receives Ack (so any subsequent error is sent via IPC).
//    - desktop_bridge::Attach: DiscoverHost (Win11 24H2 child or Classic sibling), SetParent, style conversion, MapWindowPoints, SetWindowPos(HWND_BOTTOM).
//    - D3D11Context: BGRA_SUPPORT | VIDEO_SUPPORT, multithread protection, FLIP_DISCARD (fallback to SEQUENTIAL).
//    - VideoEngine: MFStartup, SourceReader with hardware decode (software fallback), RGB32 buffer upload to D3D11 dynamic texture.
//    - Poster-frame invariant: decodes, maps, draws, and presents frame 0 before honoring pause.
//    - Sends FirstFrameMessage { sessionId, width, height, timestamp }.
// 7. [Supervisor] Pipe loop receives FirstFrameMessage:
//    - Completes TaskCompletionSource<FirstFrameResult> with success.
//    - Marks session as "Running".
// 8. [Agent] ReplaceSessionAsync:
//    - Confirms FirstFrame on new session.
//    - Stops OLD session with 3s exit timeout (kills only tracked PID if needed).
//    - Releases ApplyGate, acknowledges SetWallpaper to App.
// 9. [UI] Receives success, records applied in DB, shows success toast.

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
        // 1. Same directory as Agent (packaged application layout)
        var localPath = Path.Combine(AppContext.BaseDirectory, "nova-renderer.exe");
        if (File.Exists(localPath)) return localPath;

        // 2. Path relative to current working directory
        var cwdRelease = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "build/native/Release/nova-renderer.exe"));
        if (File.Exists(cwdRelease)) return cwdRelease;

        var cwdDebug = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "build/native/Debug/nova-renderer.exe"));
        if (File.Exists(cwdDebug)) return cwdDebug;

        // 3. Walk upwards from AppContext.BaseDirectory to find repository root with build/native/
        var currentDir = new DirectoryInfo(AppContext.BaseDirectory);
        while (currentDir != null)
        {
            var candidateRelease = Path.Combine(currentDir.FullName, "build", "native", "Release", "nova-renderer.exe");
            if (File.Exists(candidateRelease)) return candidateRelease;

            var candidateDebug = Path.Combine(currentDir.FullName, "build", "native", "Debug", "nova-renderer.exe");
            if (File.Exists(candidateDebug)) return candidateDebug;

            currentDir = currentDir.Parent;
        }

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

        // Ensure any previously active session on this monitor/session ID is stopped cleanly first
        await StopSessionAsync(sessionId, ct);

        SupervisedSession session;
        lock (_lock)
        {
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
        var pipeGuid = Guid.NewGuid().ToString("N");
        var pipeName = $"nova-renderer-{session.SessionId}-{pipeGuid}";

        // 1. Create named pipe server for the session control
        var pipeServer = new NamedPipeServerStream(
            pipeName,
            PipeDirection.InOut,
            NamedPipeServerStream.MaxAllowedServerInstances,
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
            CreateNoWindow = !session.IsWindowed,
            WorkingDirectory = Path.GetDirectoryName(_rendererExePath) ?? AppContext.BaseDirectory
        };

        Log.Information("Supervisor launching renderer: {Exe} {Args} (WorkingDir: {Dir})",
            _rendererExePath, startInfo.Arguments, startInfo.WorkingDirectory);
        ApplyTrace.Log("RendererSupervisor", "RendererPathResolved", $"Path: {_rendererExePath}, Exists: {File.Exists(_rendererExePath)}");

        if (!File.Exists(_rendererExePath))
        {
            pipeServer.Dispose();
            session.LastErrorStage = RendererErrorStage.LAUNCH;
            session.LastErrorCode = -1;
            session.LastErrorMessage = $"nova-renderer executable not found at {_rendererExePath}";
            session.FirstFrameTcs.TrySetResult(new FirstFrameResult(false, RendererErrorStage.LAUNCH, -1, session.LastErrorMessage));
            throw new FileNotFoundException(session.LastErrorMessage);
        }

        var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        process.Exited += (_, _) => OnRendererProcessExited(session);

        bool started;
        try
        {
            ApplyTrace.Log("RendererSupervisor", "ProcessStartAttempt", $"Args: {startInfo.Arguments}, WorkDir: {startInfo.WorkingDirectory}");
            started = process.Start();
        }
        catch (Exception ex)
        {
            pipeServer.Dispose();
            session.LastErrorStage = RendererErrorStage.LAUNCH;
            session.LastErrorCode = -1;
            session.LastErrorMessage = $"Failed to start nova-renderer process: {ex.Message}";
            session.FirstFrameTcs.TrySetResult(new FirstFrameResult(false, RendererErrorStage.LAUNCH, -1, session.LastErrorMessage));
            throw;
        }

        if (!started)
        {
            pipeServer.Dispose();
            session.LastErrorStage = RendererErrorStage.LAUNCH;
            session.LastErrorCode = -1;
            session.LastErrorMessage = "Process.Start returned false for nova-renderer";
            session.FirstFrameTcs.TrySetResult(new FirstFrameResult(false, RendererErrorStage.LAUNCH, -1, session.LastErrorMessage));
            throw new InvalidOperationException(session.LastErrorMessage);
        }

        session.Process = process;
        Log.Information("Renderer process started (PID: {Pid}) for session {SessionId}", process.Id, session.SessionId);
        ApplyTrace.Log("RendererSupervisor", "ProcessStarted", $"PID: {process.Id}");

        // 3. Wait for renderer to connect to pipe (5s timeout)
        ApplyTrace.Log("RendererSupervisor", "PipeCreated", $"Name: {pipeName}");
        using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        connectCts.CancelAfter(TimeSpan.FromSeconds(5));

        try
        {
            await pipeServer.WaitForConnectionAsync(connectCts.Token);
            Log.Information("Renderer (PID: {Pid}) connected to session pipe {Pipe}", process.Id, pipeName);
            ApplyTrace.Log("RendererSupervisor", "PipeConnected", $"PID: {process.Id}");
        }
        catch (Exception ex)
        {
            pipeServer.Dispose();
            try { if (!process.HasExited) process.Kill(); } catch { }
            session.LastErrorStage = RendererErrorStage.PIPE_CONNECT;
            session.LastErrorCode = -1;
            session.LastErrorMessage = $"Renderer failed to connect to control pipe within 5s: {ex.Message}";
            session.FirstFrameTcs.TrySetResult(new FirstFrameResult(false, RendererErrorStage.PIPE_CONNECT, -1, session.LastErrorMessage));
            throw new TimeoutException(session.LastErrorMessage);
        }

        // 4. Perform Hello handshake with 5s timeout
        using var helloCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        helloCts.CancelAfter(TimeSpan.FromSeconds(5));
        var helloMsg = await IpcFraming.ReadMessageAsync(pipeServer, helloCts.Token);
        if (helloMsg == null || helloMsg.Type != HelloMessage.Type)
        {
            session.LastErrorStage = RendererErrorStage.PIPE_CONNECT;
            session.LastErrorCode = -1;
            session.LastErrorMessage = $"Expected Hello message from renderer, received: {helloMsg?.Type ?? "null"}";
            session.FirstFrameTcs.TrySetResult(new FirstFrameResult(false, RendererErrorStage.PIPE_CONNECT, -1, session.LastErrorMessage));
            throw new InvalidOperationException(session.LastErrorMessage);
        }

        // Send Ack
        await IpcFraming.SendMessageAsync(pipeServer, new MessageEnvelope
        {
            ReplyTo = helloMsg.Id,
            Type = "Ack"
        }, ct);

        // 5. Start background pipe communication loop BEFORE sending Load message!
        // This guarantees that any early error message (e.g. MEDIA_OPEN or DECODER_INIT) is read and not missed.
        _ = RunSessionPipeLoopAsync(session, pipeServer, _cts.Token);

        // 6. Send Load message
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
        ApplyTrace.Log("RendererSupervisor", "LoadSent", $"Session: {session.SessionId}");

        session.State = "WaitingFirstFrame";
        SessionStateChanged?.Invoke(session.SessionId, "WaitingFirstFrame", null);
    }

    private async Task RunSessionPipeLoopAsync(SupervisedSession session, NamedPipeServerStream pipe, CancellationToken ct)
    {
        try
        {
            while (pipe.IsConnected && !ct.IsCancellationRequested)
            {
                var msg = await IpcFraming.ReadMessageAsync(pipe, ct);
                if (msg == null) break;

                ApplyTrace.Log("RendererSupervisor", "MessageReceived", $"Type: {msg.Type}");

                switch (msg.Type)
                {
                    case HeartbeatMessage.Type:
                        session.LastHeartbeat = DateTimeOffset.UtcNow;
                        break;

                    case ShellAttachResultMessage.Type:
                        var attachSuccess = true;
                        if (msg.Body is System.Text.Json.JsonElement elem && elem.TryGetProperty("success", out var s))
                        {
                            attachSuccess = s.GetBoolean();
                        }
                        session.DesktopAttached = attachSuccess;
                        Log.Information("Session {SessionId} shell attach verified: {Success}", session.SessionId, attachSuccess);
                        break;

                    case RendererErrorMessage.Type:
                        var stage = RendererErrorStage.RENDERER_EXITED;
                        long code = -1;
                        var errorMsg = "Unknown renderer error";
                        if (msg.Body is System.Text.Json.JsonElement errElem)
                        {
                            if (errElem.TryGetProperty("stage", out var st)) stage = st.GetString() ?? stage;
                            if (errElem.TryGetProperty("errorCode", out var ec)) code = ec.GetInt64();
                            if (errElem.TryGetProperty("message", out var em)) errorMsg = em.GetString() ?? errorMsg;
                        }
                        session.LastErrorStage = stage;
                        session.LastErrorCode = code;
                        session.LastErrorMessage = errorMsg;
                        Log.Error("Session {SessionId} reported renderer error: [{Stage}] ({Code}) {Error}",
                            session.SessionId, stage, code, errorMsg);
                        session.FirstFrameTcs.TrySetResult(new FirstFrameResult(false, stage, code, errorMsg));
                        session.State = "Failed";
                        SessionStateChanged?.Invoke(session.SessionId, "Failed", stage);
                        break;

                    case FirstFrameMessage.Type:
                        uint width = 0, height = 0;
                        if (msg.Body is System.Text.Json.JsonElement ffElem)
                        {
                            if (ffElem.TryGetProperty("width", out var wp)) width = wp.GetUInt32();
                            if (ffElem.TryGetProperty("height", out var hp)) height = hp.GetUInt32();
                        }
                        session.FirstFrameDecoded = true;
                        session.FirstFrameRendered = true;
                        session.FirstFramePresented = true;
                        session.DesktopVisibleAndHealthy = session.IsWindowed || session.DesktopAttached;
                        session.State = "Running";
                        Log.Information("Session {SessionId} rendered and presented first frame ({Width}x{Height}) — now Running",
                            session.SessionId, width, height);
                        ApplyTrace.Log("RendererSupervisor", "FirstFrameReceived", $"Width: {width}, Height: {height}");
                        session.FirstFrameTcs.TrySetResult(new FirstFrameResult(true, null, 0, null, width, height));
                        SessionStateChanged?.Invoke(session.SessionId, "Running", null);
                        break;

                    case TelemetryMessage.Type:
                        break;
                }
            }
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            Log.Debug(ex, "Session {SessionId} pipe loop ended: {Message}", session.SessionId, ex.Message);
        }
        finally
        {
            // If the pipe loop exited without FirstFrame, complete the TCS as failure
            session.FirstFrameTcs.TrySetResult(new FirstFrameResult(
                false,
                session.LastErrorStage ?? RendererErrorStage.RENDERER_EXITED,
                session.LastErrorCode != 0 ? session.LastErrorCode : -1,
                session.LastErrorMessage ?? "Renderer exited before presenting first frame"));

            try { pipe.Dispose(); } catch { }
            if (session.PipeServer == pipe) session.PipeServer = null;

            if (session.State == "WaitingFirstFrame")
            {
                session.State = "Failed";
                SessionStateChanged?.Invoke(session.SessionId, "Failed", session.LastErrorStage ?? RendererErrorStage.RENDERER_EXITED);
            }
        }
    }

    private void OnRendererProcessExited(SupervisedSession session)
    {
        Log.Information("Session {SessionId} process exited with code {ExitCode}",
            session.SessionId, session.Process?.ExitCode ?? -1);
        ApplyTrace.Log("RendererSupervisor", "ProcessExited", $"PID: {session.Process?.Id}, Code: {session.Process?.ExitCode}");

        if (session.IntentionallyStopping)
        {
            session.State = "Stopped";
            try { session.PipeServer?.Dispose(); } catch { }
            session.PipeServer = null;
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
                    lock (_lock)
                    {
                        if (session.IntentionallyStopping) return;
                        if (_sessions.TryGetValue(session.SessionId, out var current) && current != session) return;
                    }
                    try { session.PipeServer?.Dispose(); } catch { }
                    session.PipeServer = null;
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
            if (budget.Paused && !session.FirstFramePresented)
            {
                Log.Information("Ignoring Pause budget for session {SessionId} because first frame has not yet been presented.", session.SessionId);
                return;
            }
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
                using var exitCts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                await session.Process.WaitForExitAsync(exitCts.Token);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    if (!session.Process.HasExited)
                    {
                        Log.Warning("Session {SessionId} PID {Pid} did not exit within 3s. Killing process.",
                            sessionId, session.Process.Id);
                        session.Process.Kill();
                    }
                }
                catch { }
            }
            catch { }
        }

        try { session.PipeServer?.Dispose(); } catch { }
        session.PipeServer = null;
        session.State = "Stopped";
        SessionStateChanged?.Invoke(sessionId, "Stopped", null);

        lock (_lock)
        {
            _sessions.Remove(sessionId);
        }
    }

    public SupervisedSession? GetSession(string sessionId)
    {
        lock (_lock)
        {
            return _sessions.TryGetValue(sessionId, out var s) ? s : null;
        }
    }

    public async Task<FirstFrameResult> WaitForFirstFrameAsync(string sessionId, TimeSpan timeout, CancellationToken ct = default)
    {
        SupervisedSession? session;
        lock (_lock)
        {
            _sessions.TryGetValue(sessionId, out session);
        }

        if (session == null)
        {
            return new FirstFrameResult(false, RendererErrorStage.LAUNCH, -1, $"Session {sessionId} not found");
        }

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var timeoutTask = Task.Delay(timeout, cts.Token);

        var completedTask = await Task.WhenAny(session.FirstFrameTcs.Task, timeoutTask);
        if (completedTask == session.FirstFrameTcs.Task)
        {
            cts.Cancel();
            return await session.FirstFrameTcs.Task;
        }

        session.LastErrorStage = RendererErrorStage.FIRST_FRAME_TIMEOUT;
        session.LastErrorCode = -1;
        session.LastErrorMessage = $"Renderer did not present first frame within {timeout.TotalSeconds:F0}s timeout";
        session.State = "Failed";
        SessionStateChanged?.Invoke(sessionId, "Failed", RendererErrorStage.FIRST_FRAME_TIMEOUT);

        return new FirstFrameResult(false, RendererErrorStage.FIRST_FRAME_TIMEOUT, -1, session.LastErrorMessage);
    }

    public async Task<Result<SupervisedSession>> ReplaceSessionAsync(
        string monitorKey,
        string wallpaperPath,
        string engineId = "video",
        RenderBudgetDto? initialBudget = null,
        bool windowed = false,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(monitorKey))
            return Result<SupervisedSession>.Fail(NovaErrorCode.InternalError, "Monitor key cannot be empty.");
        if (string.IsNullOrWhiteSpace(wallpaperPath))
            return Result<SupervisedSession>.Fail(NovaErrorCode.FileNotFound, "Wallpaper path cannot be empty.");

        SupervisedSession? oldSession = null;
        lock (_lock)
        {
            oldSession = _sessions.Values.FirstOrDefault(s =>
                string.Equals(s.MonitorKey, monitorKey, StringComparison.OrdinalIgnoreCase) &&
                s.State is "Running" or "WaitingFirstFrame" or "Starting" or "Paused");
        }

        var safeKey = monitorKey.Replace('\\', '_').Replace('/', '_').Replace(':', '_');
        var newSessionId = $"session-{safeKey}-{Guid.NewGuid():N}";

        var newSession = new SupervisedSession
        {
            SessionId = newSessionId,
            MonitorKey = monitorKey,
            WallpaperPath = wallpaperPath,
            EngineId = engineId,
            IsWindowed = windowed,
            CurrentBudget = initialBudget ?? new RenderBudgetDto(1, 30, 1.0, false, false, Array.Empty<string>()),
            State = "Starting"
        };

        lock (_lock)
        {
            _sessions[newSessionId] = newSession;
        }

        try
        {
            Log.Information("Launching replacement renderer session {NewId} for monitor {Monitor} (Existing: {OldId})",
                newSessionId, monitorKey, oldSession?.SessionId ?? "none");

            await LaunchRendererProcessAsync(newSession, ct);

            var ffRes = await WaitForFirstFrameAsync(newSessionId, TimeSpan.FromSeconds(10), ct);
            if (!ffRes.Success)
            {
                Log.Error("Replacement session {NewId} failed first-frame validation: [{Stage}] ({Code}) {Error}",
                    newSessionId, ffRes.Stage, ffRes.ErrorCode, ffRes.Message);

                await StopSessionAsync(newSessionId, ct);

                return Result<SupervisedSession>.Fail(
                    NovaErrorCode.AttachFailed,
                    $"Could not apply: {ffRes.Stage} ({ffRes.ErrorCode}) - {ffRes.Message}");
            }

            Log.Information("Replacement session {NewId} confirmed presenting first frame. Stopping old session {OldId}...",
                newSessionId, oldSession?.SessionId ?? "none");

            if (oldSession != null)
            {
                await StopSessionAsync(oldSession.SessionId, ct);
            }

            return Result<SupervisedSession>.Ok(newSession);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "ReplaceSessionAsync failed for monitor {Monitor}: {Message}", monitorKey, ex.Message);
            await StopSessionAsync(newSessionId, ct);
            var stage = newSession.LastErrorStage ?? RendererErrorStage.LAUNCH;
            var code = newSession.LastErrorCode != 0 ? newSession.LastErrorCode : -1;
            return Result<SupervisedSession>.Fail(
                NovaErrorCode.AttachFailed,
                $"Could not apply: {stage} ({code}) - {ex.Message}");
        }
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
    public bool DesktopAttached { get; set; }
    public bool FirstFrameDecoded { get; set; }
    public bool FirstFramePresented { get; set; }
    public bool DesktopVisibleAndHealthy { get; set; }
    public bool IntentionallyStopping { get; set; }
    public List<DateTimeOffset> CrashTimestamps { get; } = new();

    public TaskCompletionSource<FirstFrameResult> FirstFrameTcs { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public string? LastErrorStage { get; set; }
    public long LastErrorCode { get; set; }
    public string? LastErrorMessage { get; set; }
}
