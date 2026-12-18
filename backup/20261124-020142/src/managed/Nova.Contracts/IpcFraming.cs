// Nova.Contracts – Named pipe framing and IPC transport
// Blueprint: Section 14 – IPC contract specification
// 4-byte little-endian length, then UTF-8 JSON, maximum 1 MiB per message

using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace Nova.Contracts;

public static class IpcFraming
{
    public const int MaxMessageSize = 1024 * 1024; // 1 MiB
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static async Task SendMessageAsync(Stream stream, MessageEnvelope message, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(message, JsonOptions);
        var bytes = Encoding.UTF8.GetBytes(json);

        if (bytes.Length > MaxMessageSize)
            throw new InvalidOperationException($"Message exceeds maximum size of {MaxMessageSize} bytes.");

        var lengthPrefix = BitConverter.GetBytes(bytes.Length);
        if (!BitConverter.IsLittleEndian)
            Array.Reverse(lengthPrefix);

        await stream.WriteAsync(lengthPrefix, ct);
        await stream.WriteAsync(bytes, ct);
        await stream.FlushAsync(ct);
    }

    public static async Task<MessageEnvelope?> ReadMessageAsync(Stream stream, CancellationToken ct = default)
    {
        var lengthBuffer = new byte[4];
        var bytesRead = await ReadExactAsync(stream, lengthBuffer, 4, ct);
        if (bytesRead < 4) return null;

        if (!BitConverter.IsLittleEndian)
            Array.Reverse(lengthBuffer);

        var length = BitConverter.ToInt32(lengthBuffer, 0);
        if (length <= 0 || length > MaxMessageSize)
            throw new InvalidOperationException($"Invalid message length: {length}");

        var payloadBuffer = new byte[length];
        var payloadRead = await ReadExactAsync(stream, payloadBuffer, length, ct);
        if (payloadRead < length) return null;

        var json = Encoding.UTF8.GetString(payloadBuffer);
        return JsonSerializer.Deserialize<MessageEnvelope>(json, JsonOptions);
    }

    private static async Task<int> ReadExactAsync(Stream stream, byte[] buffer, int count, CancellationToken ct)
    {
        var totalRead = 0;
        while (totalRead < count)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(totalRead, count - totalRead), ct);
            if (read == 0) break;
            totalRead += read;
        }
        return totalRead;
    }

    public static string GetUserPipeName(string baseName = "nova-agent") =>
        $"{baseName}-{Environment.UserName.ToLowerInvariant()}";
}
