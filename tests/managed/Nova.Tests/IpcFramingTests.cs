// Nova.Tests – IPC Framing and Message Contract Tests
using Nova.Contracts;
using Xunit;

namespace Nova.Tests;

public class IpcFramingTests
{
    [Fact]
    public async Task SendAndRead_MessageRoundtrip_Success()
    {
        using var ms = new MemoryStream();
        var original = new MessageEnvelope
        {
            Type = "TestType",
            ReplyTo = "msg-123",
            Body = new StatusSnapshot([], "Balanced", true, 80)
        };

        await IpcFraming.SendMessageAsync(ms, original);
        ms.Position = 0;

        var received = await IpcFraming.ReadMessageAsync(ms);
        Assert.NotNull(received);
        Assert.Equal("TestType", received.Type);
        Assert.Equal("msg-123", received.ReplyTo);
    }

    [Fact]
    public async Task ReadMessage_EmptyStream_ReturnsNull()
    {
        using var ms = new MemoryStream();
        var received = await IpcFraming.ReadMessageAsync(ms);
        Assert.Null(received);
    }
}
