// Nova.Contracts – Named pipe AgentClient for App-to-Agent IPC with auto-reconnection
// Blueprint: Section 14 – IPC contract specification & IAgentClient interface

using System.IO.Pipes;
using System.Text.Json;

namespace Nova.Contracts;

public interface IAgentClient : IAsyncDisposable
{
    bool IsConnected { get; }
    Task<bool> EnsureConnectedAsync(int timeoutMs = 2000, CancellationToken ct = default);
    Task<StatusSnapshot?> GetStatusAsync(CancellationToken ct = default);
    Task<bool> SendManualPauseAsync(bool paused, CancellationToken ct = default);
    Task<bool> SendSetWallpaperAsync(SetWallpaperMessage msg, CancellationToken ct = default);
    Task<bool> SendStopWallpaperAsync(StopWallpaperMessage msg, CancellationToken ct = default);
}

public sealed class AgentClient : IAgentClient
{
    private readonly string _pipeName;
    private NamedPipeClientStream? _pipe;
    private readonly Lock _lock = new();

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

    public async Task<StatusSnapshot?> GetStatusAsync(CancellationToken ct = default)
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

    public async Task<bool> SendManualPauseAsync(bool paused, CancellationToken ct = default)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            if (!await EnsureConnectedAsync(2000, ct)) return false;

            var request = new MessageEnvelope
            {
                Type = ManualPauseMessage.Type,
                Body = new ManualPauseMessage(paused)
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

    public async Task<bool> SendSetWallpaperAsync(SetWallpaperMessage msg, CancellationToken ct = default)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            if (!await EnsureConnectedAsync(2000, ct)) return false;

            var request = new MessageEnvelope
            {
                Type = SetWallpaperMessage.Type,
                Body = msg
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

    public async Task<bool> SendStopWallpaperAsync(StopWallpaperMessage msg, CancellationToken ct = default)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            if (!await EnsureConnectedAsync(2000, ct)) return false;

            var request = new MessageEnvelope
            {
                Type = StopWallpaperMessage.Type,
                Body = msg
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

    public ValueTask DisposeAsync()
    {
        lock (_lock)
        {
            _pipe?.Dispose();
            _pipe = null;
        }
        return ValueTask.CompletedTask;
    }
}
