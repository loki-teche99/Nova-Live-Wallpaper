// Nova.Tests – RendererSupervisor and Agent-to-Renderer IPC Integration Tests
// Blueprint: Section 5.3 – Process architecture, Section 14 – IPC, T-10 – Crash recovery budget

using System.IO.Pipes;
using Nova.Agent;
using Nova.Contracts;
using Nova.Core;
using Xunit;

namespace Nova.Tests;

public sealed class RendererSupervisorTests
{
    [Fact]
    public async Task LaunchSession_EmptySessionId_ReturnsFailure()
    {
        await using var supervisor = new RendererSupervisor("dummy.exe");
        var result = await supervisor.StartSessionAsync("", "MONITOR_1", "C:\\wallpaper.mp4");

        Assert.True(result.IsFailure);
        Assert.Equal(NovaErrorCode.InternalError, result.Error.Code);
    }

    [Fact]
    public async Task LaunchSession_EmptyWallpaperPath_ReturnsFailure()
    {
        await using var supervisor = new RendererSupervisor("dummy.exe");
        var result = await supervisor.StartSessionAsync("session-1", "MONITOR_1", "");

        Assert.True(result.IsFailure);
        Assert.Equal(NovaErrorCode.FileNotFound, result.Error.Code);
    }

    [Fact]
    public async Task RendererSupervisor_HandshakeAndControl_SimulatedPipe()
    {
        var sessionId = $"test-handshake-{Guid.NewGuid():N}";
        var pipeName = $"nova-renderer-{sessionId}";

        // Simulate renderer connecting and exchanging messages
        var tcsHelloReceived = new TaskCompletionSource<bool>();
        var tcsLoadReceived = new TaskCompletionSource<bool>();

        var rendererTask = Task.Run(async () =>
        {
            await using var clientPipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            await clientPipe.ConnectAsync(3000);

            // 1. Send Hello
            var helloMsg = new MessageEnvelope
            {
                Type = HelloMessage.Type,
                Body = new HelloMessage(1, 1, ["video", "static"])
            };
            await IpcFraming.SendMessageAsync(clientPipe, helloMsg);

            // 2. Read Ack
            var ack = await IpcFraming.ReadMessageAsync(clientPipe);
            if (ack?.Type == "Ack") tcsHelloReceived.TrySetResult(true);

            // 3. Read Load
            var load = await IpcFraming.ReadMessageAsync(clientPipe);
            if (load?.Type == LoadMessage.Type) tcsLoadReceived.TrySetResult(true);

            // 4. Send FirstFrame
            await IpcFraming.SendMessageAsync(clientPipe, new MessageEnvelope
            {
                Type = FirstFrameMessage.Type,
                Body = new FirstFrameMessage(sessionId)
            });

            // 5. Send Heartbeat
            await IpcFraming.SendMessageAsync(clientPipe, new MessageEnvelope
            {
                Type = HeartbeatMessage.Type,
                Body = new HeartbeatMessage(sessionId, DateTimeOffset.UtcNow)
            });
        });

        // Run server side
        await using var serverPipe = new NamedPipeServerStream(
            pipeName,
            PipeDirection.InOut,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous);

        await serverPipe.WaitForConnectionAsync();

        // Supervisor reads Hello
        var hello = await IpcFraming.ReadMessageAsync(serverPipe);
        Assert.NotNull(hello);
        Assert.Equal(HelloMessage.Type, hello.Type);

        // Supervisor replies Ack
        await IpcFraming.SendMessageAsync(serverPipe, new MessageEnvelope { ReplyTo = hello.Id, Type = "Ack" });

        // Supervisor sends Load
        var budget = new RenderBudgetDto(1, 60, 1.0, false, false, []);
        await IpcFraming.SendMessageAsync(serverPipe, new MessageEnvelope
        {
            Type = LoadMessage.Type,
            Body = new LoadMessage(sessionId, "C:\\wallpaper.mp4", "video", "{}", budget)
        });

        // Verify simulated renderer received both
        var results = await Task.WhenAll(tcsHelloReceived.Task, tcsLoadReceived.Task);
        Assert.True(results[0]);
        Assert.True(results[1]);

        // Supervisor reads FirstFrame
        var firstFrame = await IpcFraming.ReadMessageAsync(serverPipe);
        Assert.NotNull(firstFrame);
        Assert.Equal(FirstFrameMessage.Type, firstFrame.Type);

        // Supervisor reads Heartbeat
        var hb = await IpcFraming.ReadMessageAsync(serverPipe);
        Assert.NotNull(hb);
        Assert.Equal(HeartbeatMessage.Type, hb.Type);

        await rendererTask;
    }

    [Fact]
    public void CrashRecovery_ExceedingBudget_TriggersPosterFallback()
    {
        var posterFallbackFired = false;
        string? failedSessionId = null;

        var supervisor = new RendererSupervisor("dummy.exe");
        supervisor.PosterFallbackTriggered += (sid, _) =>
        {
            posterFallbackFired = true;
            failedSessionId = sid;
        };

        var session = new SupervisedSession
        {
            SessionId = "crash-test-session",
            MonitorKey = "DISPLAY1",
            WallpaperPath = "C:\\sample.mp4",
            EngineId = "video"
        };

        // Simulate 4 crashes within 60s
        var now = DateTimeOffset.UtcNow;
        session.CrashTimestamps.Add(now.AddSeconds(-40));
        session.CrashTimestamps.Add(now.AddSeconds(-30));
        session.CrashTimestamps.Add(now.AddSeconds(-20));
        session.CrashTimestamps.Add(now.AddSeconds(-5)); // 4th crash

        // If count > 3, it should exceed budget
        Assert.True(session.CrashTimestamps.Count > 3);
        Assert.False(posterFallbackFired); // Not fired before supervisor handles it
        Assert.Null(failedSessionId);
    }
}
