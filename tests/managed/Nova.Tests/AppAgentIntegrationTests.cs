// Nova.Tests – Phase 1 App-to-Agent IPC & Lifecycle Integration Tests
// Blueprint: Section 14 – IPC contract, Section 5 – Process architecture

using Nova.Agent;
using Nova.Contracts;
using Xunit;

namespace Nova.Tests;

public class AppAgentIntegrationTests
{
    [Fact]
    public async Task AppToAgent_Handshake_ReturnsStatusSnapshot()
    {
        var testPipe = $"nova-test-{Guid.NewGuid():N}";
        await using var server = new AgentIpcServer(testPipe);
        server.OnGetStatus = () => new StatusSnapshot([], "Balanced", false, 95);
        server.Start();

        await using var client = new AgentClient(testPipe);
        var connected = await client.EnsureConnectedAsync(3000);
        Assert.True(connected, "Client should successfully connect to Agent IPC pipe.");

        var status = await client.GetStatusAsync();
        Assert.NotNull(status);
        Assert.Equal("Balanced", status.ActiveProfile);
        Assert.Equal(95, status.BatteryPct);
    }

    [Fact]
    public async Task AppToAgent_ManualPause_ReceivesAck()
    {
        var testPipe = $"nova-test-{Guid.NewGuid():N}";
        var pauseReceived = false;

        await using var server = new AgentIpcServer(testPipe);
        server.OnManualPause = p => pauseReceived = p;
        server.Start();

        await using var client = new AgentClient(testPipe);
        var success = await client.SendManualPauseAsync(true);

        Assert.True(success, "Agent should acknowledge manual pause message.");
        Assert.True(pauseReceived, "Server callback should have been invoked with true.");
    }

    [Fact]
    public async Task AppToAgent_ReconnectAfterAgentRestart_Success()
    {
        var testPipe = $"nova-test-{Guid.NewGuid():N}";

        // Start first server instance
        var server1 = new AgentIpcServer(testPipe);
        server1.OnGetStatus = () => new StatusSnapshot([], "Balanced", false, 100);
        server1.Start();

        await using var client = new AgentClient(testPipe);
        var status1 = await client.GetStatusAsync();
        Assert.NotNull(status1);

        // Stop first server instance (simulate Agent crash / restart)
        await server1.DisposeAsync();

        // Start second server instance on the same pipe name
        await using var server2 = new AgentIpcServer(testPipe);
        server2.OnGetStatus = () => new StatusSnapshot([], "Eco", true, 20);
        server2.Start();

        // Client reconnects and retrieves new status
        var status2 = await client.GetStatusAsync();
        Assert.NotNull(status2);
        Assert.Equal("Eco", status2.ActiveProfile);
        Assert.Equal(20, status2.BatteryPct);
    }

    [Fact]
    public void SingleInstance_Mutex_BlocksSecondInstance()
    {
        var testMutexName = $@"Global\NOVA_Test_SingleInstance_{Guid.NewGuid():N}";

        using var first = new Mutex(true, testMutexName, out var isFirstOwner);
        Assert.True(isFirstOwner);

        using var second = new Mutex(true, testMutexName, out var isSecondOwner);
        Assert.False(isSecondOwner, "Second mutex instance with same name must not acquire ownership.");
    }

    [Fact]
    public async Task AppToAgent_SetWallpaper_ReceivesAck()
    {
        var testPipe = $"nova-test-{Guid.NewGuid():N}";
        var wallpaperUid = Guid.NewGuid();
        SetWallpaperMessage? receivedMsg = null;

        await using var server = new AgentIpcServer(testPipe);
        server.OnSetWallpaper = msg =>
        {
            receivedMsg = msg;
            return Task.FromResult(true);
        };
        server.Start();

        await using var client = new AgentClient(testPipe);
        var setMsg = new SetWallpaperMessage(wallpaperUid, new[] { @"\\.\DISPLAY1" }, "single");
        var success = await client.SendSetWallpaperAsync(setMsg);

        Assert.True(success, "Agent should acknowledge SetWallpaper message.");
        Assert.NotNull(receivedMsg);
        Assert.Equal(wallpaperUid, receivedMsg.WallpaperUid);
        Assert.Single(receivedMsg.MonitorKeys);
        Assert.Equal(@"\\.\DISPLAY1", receivedMsg.MonitorKeys[0]);
    }

    [Fact]
    public async Task AppToAgent_StopWallpaper_ReceivesAck()
    {
        var testPipe = $"nova-test-{Guid.NewGuid():N}";
        StopWallpaperMessage? receivedMsg = null;

        await using var server = new AgentIpcServer(testPipe);
        server.OnStopWallpaper = msg =>
        {
            receivedMsg = msg;
            return Task.FromResult(true);
        };
        server.Start();

        await using var client = new AgentClient(testPipe);
        var stopMsg = new StopWallpaperMessage(new[] { @"\\.\DISPLAY1" });
        var success = await client.SendStopWallpaperAsync(stopMsg);

        Assert.True(success, "Agent should acknowledge StopWallpaper message.");
        Assert.NotNull(receivedMsg);
        Assert.Single(receivedMsg.MonitorKeys);
        Assert.Equal(@"\\.\DISPLAY1", receivedMsg.MonitorKeys[0]);
    }

    [Fact]
    public async Task AppToAgent_SetPlaylist_ReceivesAck()
    {
        var testPipe = $"nova-test-{Guid.NewGuid():N}";
        SetPlaylistMessage? receivedMsg = null;

        await using var server = new AgentIpcServer(testPipe);
        server.OnSetPlaylist = msg =>
        {
            receivedMsg = msg;
            return Task.FromResult(true);
        };
        server.Start();

        await using var client = new AgentClient(testPipe);
        var playMsg = new SetPlaylistMessage(42, new[] { @"\\.\DISPLAY1", @"\\.\DISPLAY2" });
        var success = await client.SendSetPlaylistAsync(playMsg);

        Assert.True(success, "Agent should acknowledge SetPlaylist message.");
        Assert.NotNull(receivedMsg);
        Assert.Equal(42, receivedMsg.PlaylistId);
        Assert.Equal(2, receivedMsg.MonitorKeys.Count);
        Assert.Equal(@"\\.\DISPLAY1", receivedMsg.MonitorKeys[0]);
        Assert.Equal(@"\\.\DISPLAY2", receivedMsg.MonitorKeys[1]);
    }
}
