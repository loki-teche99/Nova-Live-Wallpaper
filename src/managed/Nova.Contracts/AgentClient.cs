// Nova.Contracts – Named pipe AgentClient for App-to-Agent IPC with auto-reconnection
// Blueprint: Section 14 – IPC contract specification & IAgentClient interface

using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;

namespace Nova.Contracts;

public interface IAgentClient : IAsyncDisposable
{
    bool IsConnected { get; }
    Task<bool> EnsureConnectedAsync(int timeoutMs = 2000, CancellationToken ct = default);
    Task<StatusSnapshot?> GetStatusAsync(CancellationToken ct = default);
    Task<bool> SendManualPauseAsync(bool paused, CancellationToken ct = default);
    Task<bool> SendSetAutoPauseModeAsync(string mode, CancellationToken ct = default);
    Task<bool> SendSetWallpaperAsync(SetWallpaperMessage msg, CancellationToken ct = default);
    Task<IpcResult> SendSetWallpaperResultAsync(SetWallpaperMessage msg, CancellationToken ct = default);
    Task<bool> SendStopWallpaperAsync(StopWallpaperMessage msg, CancellationToken ct = default);
    Task<bool> SendSetPlaylistAsync(SetPlaylistMessage msg, CancellationToken ct = default);
}

public sealed class AgentClient : IAgentClient
{
    private readonly string _pipeName;
    private NamedPipeClientStream? _pipe;
    private readonly Lock _lock = new();
    private readonly SemaphoreSlim _ipcSemaphore = new(1, 1);

    public bool IsConnected => _pipe is { IsConnected: true };

    public AgentClient(string? pipeName = null)
    {
        _pipeName = pipeName ?? IpcFraming.GetUserPipeName();
    }

    public async Task<bool> EnsureConnectedAsync(int timeoutMs = 2000, CancellationToken ct = default)
    {
        lock (_lock)
        {
            if (_pipe is { IsConnected: true }) return true;
            _pipe?.Dispose();
            _pipe = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        }

        try
        {
            using var timeoutCts = new CancellationTokenSource(timeoutMs);
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);
            await _pipe.ConnectAsync(linkedCts.Token);
            return true;
        }
        catch
        {
            lock (_lock)
            {
                _pipe?.Dispose();
                _pipe = null;
            }
            return false;
        }
    }

    private async Task<bool> SendCommandInternalAsync(MessageEnvelope request, CancellationToken ct)
    {
        ApplyTrace.Log("AgentClient", "SemaphoreWaitStart");
        using var semCts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, semCts.Token);
        try
        {
            await _ipcSemaphore.WaitAsync(linkedCts.Token);
        }
        catch (OperationCanceledException)
        {
            ApplyTrace.Log("AgentClient", "SemaphoreWaitTimeout");
            return false;
        }
        ApplyTrace.Log("AgentClient", "SemaphoreAcquired");

        try
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                if (!await EnsureConnectedAsync(2000, ct)) return false;

                try
                {
                    ApplyTrace.Log("AgentClient", "RequestSent", $"Type: {request.Type}, Id: {request.Id}");
                    var sw = Stopwatch.StartNew();
                    await IpcFraming.SendMessageAsync(_pipe!, request, ct);
                    var response = await IpcFraming.ReadMessageAsync(_pipe!, ct);
                    sw.Stop();
                    ApplyTrace.Log("AgentClient", "ResponseReceived", $"Type: {response?.Type ?? "null"}, ElapsedMs: {sw.ElapsedMilliseconds}");

                    if (response == null)
                    {
                        lock (_lock) { _pipe?.Dispose(); _pipe = null; }
                        continue;
                    }

                    return response.Type == "Ack";
                }
                catch
                {
                    lock (_lock)
                    {
                        _pipe?.Dispose();
                        _pipe = null;
                    }
                    if (attempt == 1) return false;
                }
            }

            return false;
        }
        finally
        {
            _ipcSemaphore.Release();
            ApplyTrace.Log("AgentClient", "SemaphoreReleased");
        }
    }

    public async Task<StatusSnapshot?> GetStatusAsync(CancellationToken ct = default)
    {
        await _ipcSemaphore.WaitAsync(ct);
        try
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                if (!await EnsureConnectedAsync(2000, ct)) return null;

                var request = new MessageEnvelope
                {
                    Type = GetStatusMessage.Type,
                    Body = new GetStatusMessage()
                };

                try
                {
                    await IpcFraming.SendMessageAsync(_pipe!, request, ct);
                    var response = await IpcFraming.ReadMessageAsync(_pipe!, ct);

                    if (response == null)
                    {
                        lock (_lock) { _pipe?.Dispose(); _pipe = null; }
                        continue;
                    }

                    if (response.Body is JsonElement element)
                    {
                        return JsonSerializer.Deserialize<StatusSnapshot>(element.GetRawText(), new JsonSerializerOptions
                        {
                            PropertyNameCaseInsensitive = true
                        });
                    }
                    return response.Body as StatusSnapshot;
                }
                catch
                {
                    lock (_lock)
                    {
                        _pipe?.Dispose();
                        _pipe = null;
                    }
                    if (attempt == 1) return null;
                }
            }

            return null;
        }
        finally
        {
            _ipcSemaphore.Release();
        }
    }

    public Task<bool> SendManualPauseAsync(bool paused, CancellationToken ct = default) =>
        SendCommandInternalAsync(new MessageEnvelope
        {
            Type = ManualPauseMessage.Type,
            Body = new ManualPauseMessage(paused)
        }, ct);

    public Task<bool> SendSetAutoPauseModeAsync(string mode, CancellationToken ct = default) =>
        SendCommandInternalAsync(new MessageEnvelope
        {
            Type = SetAutoPauseModeMessage.Type,
            Body = new SetAutoPauseModeMessage(mode)
        }, ct);

    private async Task<IpcResult> SendCommandWithResultInternalAsync(MessageEnvelope request, CancellationToken ct)
    {
        ApplyTrace.Log("AgentClient", "SemaphoreWaitStart");
        using var semCts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, semCts.Token);
        try
        {
            await _ipcSemaphore.WaitAsync(linkedCts.Token);
        }
        catch (OperationCanceledException)
        {
            ApplyTrace.Log("AgentClient", "SemaphoreWaitTimeout");
            return IpcResult.Fail("SemaphoreTimeout", "IPC client semaphore timed out waiting for access");
        }
        ApplyTrace.Log("AgentClient", "SemaphoreAcquired");

        try
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                if (!await EnsureConnectedAsync(2000, ct))
                    return IpcResult.Fail("IpcConnectionFailed", "Could not connect to NOVA Agent IPC service.");

                try
                {
                    ApplyTrace.Log("AgentClient", "RequestSent", $"Type: {request.Type}, Id: {request.Id}");
                    var sw = Stopwatch.StartNew();
                    await IpcFraming.SendMessageAsync(_pipe!, request, ct);
                    var response = await IpcFraming.ReadMessageAsync(_pipe!, ct);
                    sw.Stop();
                    ApplyTrace.Log("AgentClient", "ResponseReceived", $"Type: {response?.Type ?? "null"}, ElapsedMs: {sw.ElapsedMilliseconds}");

                    if (response == null)
                    {
                        lock (_lock) { _pipe?.Dispose(); _pipe = null; }
                        continue;
                    }

                    if (response.Type == "Ack")
                    {
                        return IpcResult.Ok();
                    }

                    if (response.Type == "Error")
                    {
                        var code = "APPLY_FAILED";
                        var msg = "Agent rejected request";
                        if (response.Body is JsonElement elem)
                        {
                            if (elem.TryGetProperty("code", out var c)) code = c.GetString() ?? code;
                            if (elem.TryGetProperty("message", out var m)) msg = m.GetString() ?? msg;
                            else if (elem.TryGetProperty("userMessage", out var um)) msg = um.GetString() ?? msg;
                        }
                        return IpcResult.Fail(code, msg);
                    }

                    return IpcResult.Fail("UnexpectedResponse", $"Unexpected response from Agent: {response.Type}");
                }
                catch (Exception ex)
                {
                    lock (_lock)
                    {
                        _pipe?.Dispose();
                        _pipe = null;
                    }
                    if (attempt == 1)
                        return IpcResult.Fail("IpcError", $"IPC communication error: {ex.Message}");
                }
            }

            return IpcResult.Fail("IpcTimeout", "Failed to communicate with Agent after 2 attempts.");
        }
        finally
        {
            _ipcSemaphore.Release();
            ApplyTrace.Log("AgentClient", "SemaphoreReleased");
        }
    }

    public async Task<bool> SendSetWallpaperAsync(SetWallpaperMessage msg, CancellationToken ct = default)
    {
        var res = await SendSetWallpaperResultAsync(msg, ct);
        return res.Success;
    }

    public Task<IpcResult> SendSetWallpaperResultAsync(SetWallpaperMessage msg, CancellationToken ct = default) =>
        SendCommandWithResultInternalAsync(new MessageEnvelope
        {
            Type = SetWallpaperMessage.Type,
            Body = msg
        }, ct);

    public Task<bool> SendStopWallpaperAsync(StopWallpaperMessage msg, CancellationToken ct = default) =>
        SendCommandInternalAsync(new MessageEnvelope
        {
            Type = StopWallpaperMessage.Type,
            Body = msg
        }, ct);

    public Task<bool> SendSetPlaylistAsync(SetPlaylistMessage msg, CancellationToken ct = default) =>
        SendCommandInternalAsync(new MessageEnvelope
        {
            Type = SetPlaylistMessage.Type,
            Body = msg
        }, ct);

    public ValueTask DisposeAsync()
    {
        lock (_lock)
        {
            _pipe?.Dispose();
            _pipe = null;
        }
        _ipcSemaphore.Dispose();
        return ValueTask.CompletedTask;
    }
}
