// Nova.Agent – Agent IPC Server
// Blueprint: Section 14 – IPC Server implementation with clean cancellation

using System.IO.Pipes;
using System.Text.Json;
using Nova.Contracts;
using Nova.Core.Power;
using Serilog;

namespace Nova.Agent;

public sealed class AgentIpcServer : IAsyncDisposable
{
    private readonly string _pipeName;
    private readonly CancellationTokenSource _cts = new();
    private Task? _serverTask;
    private NamedPipeServerStream? _currentWaitingServer;
    private readonly Lock _lock = new();

    public Func<StatusSnapshot>? OnGetStatus { get; set; }
    public Action<bool>? OnManualPause { get; set; }
    public Func<SetWallpaperMessage, Task<bool>>? OnSetWallpaper { get; set; }
    public Func<StopWallpaperMessage, Task<bool>>? OnStopWallpaper { get; set; }

    public AgentIpcServer(string? pipeName = null)
    {
        _pipeName = pipeName ?? IpcFraming.GetUserPipeName();
    }

    public void Start()
    {
        _serverTask = RunPipeServerAsync(_pipeName, _cts.Token);
    }

    private async Task RunPipeServerAsync(string pipeName, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            NamedPipeServerStream? pipeServer = null;
            try
            {
                pipeServer = new NamedPipeServerStream(
                    pipeName,
                    PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous);

                lock (_lock)
                {
                    if (ct.IsCancellationRequested)
                    {
                        pipeServer.Dispose();
                        break;
                    }
                    _currentWaitingServer = pipeServer;
                }

                await pipeServer.WaitForConnectionAsync(ct);

                lock (_lock)
                {
                    _currentWaitingServer = null;
                }

                _ = HandleClientAsync(pipeServer, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                pipeServer?.Dispose();
                break;
            }
            catch (Exception ex)
            {
                pipeServer?.Dispose();
                if (ct.IsCancellationRequested) break;
                Log.Warning(ex, "Error accepting pipe connection: {Message}", ex.Message);
                await Task.Delay(100, ct);
            }
        }
    }

    private async Task HandleClientAsync(NamedPipeServerStream pipe, CancellationToken ct)
    {
        using (pipe)
        {
            try
            {
                while (pipe.IsConnected && !ct.IsCancellationRequested)
                {
                    var msg = await IpcFraming.ReadMessageAsync(pipe, ct);
                    if (msg == null) break;

                    MessageEnvelope response;
                    switch (msg.Type)
                    {
                        case GetStatusMessage.Type:
                            var status = OnGetStatus != null
                                ? OnGetStatus()
                                : new StatusSnapshot([], "Balanced", false, 100);
                            response = new MessageEnvelope
                            {
                                ReplyTo = msg.Id,
                                Type = "StatusSnapshot",
                                Body = status
                            };
                            break;

                        case ManualPauseMessage.Type:
                            var pauseVal = true;
                            if (msg.Body is JsonElement elem && elem.TryGetProperty("paused", out var prop))
                            {
                                pauseVal = prop.GetBoolean();
                            }
                            OnManualPause?.Invoke(pauseVal);
                            response = new MessageEnvelope
                            {
                                ReplyTo = msg.Id,
                                Type = "Ack"
                            };
                            break;

                        case SetWallpaperMessage.Type:
                            bool success = false;
                            if (OnSetWallpaper != null && msg.Body is JsonElement setElem)
                            {
                                try
                                {
                                    var setMsg = JsonSerializer.Deserialize<SetWallpaperMessage>(setElem.GetRawText(), new JsonSerializerOptions
                                    {
                                        PropertyNameCaseInsensitive = true
                                    });
                                    if (setMsg != null)
                                    {
                                        success = await OnSetWallpaper(setMsg);
                                    }
                                }
                                catch (Exception ex)
                                {
                                    Log.Warning(ex, "Failed to parse SetWallpaper message: {Message}", ex.Message);
                                }
                            }
                            response = new MessageEnvelope
                            {
                                ReplyTo = msg.Id,
                                Type = success ? "Ack" : "Error",
                                Body = success ? null : new ErrorMessage("APPLY_FAILED", "Failed to apply wallpaper")
                            };
                            break;

                        case StopWallpaperMessage.Type:
                            bool stopSuccess = false;
                            if (OnStopWallpaper != null && msg.Body is JsonElement stopElem)
                            {
                                try
                                {
                                    var stopMsg = JsonSerializer.Deserialize<StopWallpaperMessage>(stopElem.GetRawText(), new JsonSerializerOptions
                                    {
                                        PropertyNameCaseInsensitive = true
                                    });
                                    if (stopMsg != null)
                                    {
                                        stopSuccess = await OnStopWallpaper(stopMsg);
                                    }
                                }
                                catch (Exception ex)
                                {
                                    Log.Warning(ex, "Failed to parse StopWallpaper message: {Message}", ex.Message);
                                }
                            }
                            response = new MessageEnvelope
                            {
                                ReplyTo = msg.Id,
                                Type = stopSuccess ? "Ack" : "Error",
                                Body = stopSuccess ? null : new ErrorMessage("STOP_FAILED", "Failed to stop wallpaper")
                            };
                            break;

                        default:
                            response = new MessageEnvelope
                            {
                                ReplyTo = msg.Id,
                                Type = "Ack"
                            };
                            break;
                    }

                    await IpcFraming.SendMessageAsync(pipe, response, ct);
                }
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Client connection ended: {Message}", ex.Message);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        lock (_lock)
        {
            _currentWaitingServer?.Dispose();
            _currentWaitingServer = null;
        }

        if (_serverTask != null)
        {
            try
            {
                await _serverTask;
            }
            catch (OperationCanceledException) { }
            catch (ObjectDisposedException) { }
        }
        _cts.Dispose();
    }
}
