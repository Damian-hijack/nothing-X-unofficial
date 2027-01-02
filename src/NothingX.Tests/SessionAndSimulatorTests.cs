using NothingX.Core.Bridge;
using NothingX.Core.Protocol;
using NothingX.Core.Settings;
using NothingX.Core.Transport;
using Xunit;

namespace NothingX.Tests;

public class SessionAndSimulatorTests
{
    [Fact]
    public async Task FullSimulatedSessionHandshakeAndMutationsWork()
    {
        var settings = new AppSettings { SimulatorMode = true, BatteryPollSeconds = 60 };
        await using var session = new NothingDeviceSession(settings);
        var sim = new SimulatedNothingDevice("cmf_buds_pro_2");
        session.AttachTransport(sim);

        await session.ConnectAsync(new PairedDeviceInfo("sim:cmf_buds_pro_2", "CMF Buds Pro 2", "AA:BB:CC:11:22:33", true, true, true));

        Assert.True(session.State.IsConnected);
        Assert.Equal("B187", session.State.ModelCode);
        Assert.Equal("1.0.1.74", session.State.FirmwareVersion);
        Assert.Equal(86, session.State.Battery.Left.Level);
        Assert.NotEmpty(session.State.Gestures);
        Assert.True(session.State.DualConnectionStatusKnown);
        Assert.True(session.State.DualConnectionEnabled);
        Assert.Equal(2, session.State.DualDevices.Count);
        Assert.Contains(session.State.DualDevices, d => d.IsCurrentHost && d.Name == "Windows Workstation");
        Assert.Contains(session.State.DualDevices, d => !d.IsCurrentHost && d.Name == "Nothing Phone (3)");

        Assert.True(await session.SetAncAsync(AncMode.Transparency, AncStrength.Adaptive));
        Assert.Equal(AncMode.Transparency, session.State.AncMode);

        Assert.True(await session.SetEnhancedBassAsync(true, 5));
        Assert.Equal(5, session.State.BassEnhanceLevel);

        Assert.True(await session.SetLowLatencyAsync(true));
        Assert.True(settings.SavedLowLatencyByMac["AA:BB:CC:11:22:33"]);

        // Test live unsolicited push update
        sim.EmitBatteryPush(72, 70, 50, caseCharging: true);
        Assert.Equal(72, session.State.Battery.Left.Level);
        Assert.True(session.State.Battery.Case.IsCharging);
    }

    [Fact]
    public async Task AppBridgeHandlerDispatchesJsonRpcCorrectly()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"nothingx-test-{Guid.NewGuid():N}");
        try
        {
            var settings = new AppSettings { SimulatorMode = true, BatteryPollSeconds = 60 };
            await using var session = new NothingDeviceSession(settings);
            session.AttachTransport(new SimulatedNothingDevice("ear_3"));
            var bridge = new AppBridgeHandler(session, settings, tempDir, _ => new SimulatedNothingDevice("ear_3"));

            var connRes = await bridge.HandleAsync("""{"id":"1","action":"connect","payload":{"id":"sim:ear_3","name":"Nothing Ear (3)","simulated":true}}""");
            Assert.True(connRes.Ok);
            Assert.Equal("B173", session.State.ModelCode);

            var ancRes = await bridge.HandleAsync("""{"id":"2","action":"setAnc","payload":{"mode":"NoiseCancellation","strength":"Adaptive"}}""");
            Assert.True(ancRes.Ok);
            Assert.Equal(AncMode.NoiseCancellation, session.State.AncMode);
            Assert.Equal(AncStrength.Adaptive, session.State.AncStrength);

            var eqRes = await bridge.HandleAsync("""{"id":"3","action":"setCustomEq","payload":{"bass":3,"mid":-1,"treble":2}}""");
            Assert.True(eqRes.Ok);
            Assert.Equal(3f, session.State.CustomBass, 2);

            var badRes = await bridge.HandleAsync("""{"id":"4","action":"unknownAction"}""");
            Assert.False(badRes.Ok);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task Bridge_UpdateSettingsTheme_And_RealConnectOverridesSimulator()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"nothingx-test-{Guid.NewGuid():N}");
        try
        {
            var settings = new AppSettings { SimulatorMode = true, Theme = "dark", BatteryPollSeconds = 60 };
            await using var session = new NothingDeviceSession(settings);
            bool? lastTransportSim = null;
            string? appliedTheme = null;

            var bridge = new AppBridgeHandler(
                session,
                settings,
                tempDir,
                sim =>
                {
                    lastTransportSim = sim;
                    return new SimulatedNothingDevice("ear_2");
                },
                setThemeAction: t => appliedTheme = t);

            var themeRes = await bridge.HandleAsync("""{"id":"1","action":"updateSettings","payload":{"theme":"light"}}""");
            Assert.True(themeRes.Ok);
            Assert.Equal("light", settings.Theme);
            Assert.Equal("light", appliedTheme);

            // Explicit simulated=false must switch back from SimulatorMode=true
            var connRes = await bridge.HandleAsync("""{"id":"2","action":"connect","payload":{"id":"bt:1","name":"Nothing Ear (2)","macAddress":"11:22:33:44:55:66","simulated":false}}""");
            Assert.True(connRes.Ok);
            Assert.False(settings.SimulatorMode);
            Assert.False(lastTransportSim);

            // Clicking a temporary Demo catalog card must NOT persist SimulatorMode=true
            var demoRes = await bridge.HandleAsync("""{"id":"3","action":"connect","payload":{"id":"sim:ear_2","name":"ear_2","simulated":true}}""");
            Assert.True(demoRes.Ok);
            Assert.False(settings.SimulatorMode);
            Assert.True(lastTransportSim);

            // discoverDevices must still query real Bluetooth (simulated=false) even while viewing a temp Demo card
            var discRes = await bridge.HandleAsync("""{"id":"4","action":"discoverDevices"}""");
            Assert.True(discRes.Ok);
            Assert.False(lastTransportSim);

            // Verify state & catalog serialize cleanly with AppBridgeHandler.JsonOptions
            string stateJson = System.Text.Json.JsonSerializer.Serialize(new { type = "state", data = session.State }, AppBridgeHandler.JsonOptions);
            Assert.Contains("\"modelCode\"", stateJson);
            string catJson = System.Text.Json.JsonSerializer.Serialize(NothingX.Core.Devices.DeviceCatalog.All, AppBridgeHandler.JsonOptions);
            Assert.Contains("cmf_buds_pro_2", catJson);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task SetCommandQueueSerializesAndTimesOutGracefully()
    {
        int calls = 0;
        using var queue = new SetCommandQueue(
            async (_, _, _) =>
            {
                calls++;
                await Task.Delay(5);
            },
            () => (byte)calls,
            TimeSpan.FromMilliseconds(80));

        bool timedOut = false;
        queue.TimedOut += (_, _, _) => timedOut = true;

        bool acked = await queue.EnqueueAsync(NothingCommands.SetAnc, [0x01, 0x05, 0x00]);
        Assert.False(acked);
        Assert.True(timedOut);
    }

    [Fact]
    public void FormatError_DeduplicatesRepeatedComExceptionLines()
    {
        var ex = new InvalidOperationException(
            "Only one usage of each socket address.\r\n\r\nOnly one usage of each socket address.\r\n");
        string cleaned = NothingDeviceSession.FormatError(ex);
        Assert.Equal("Only one usage of each socket address.", cleaned);
    }

    [Fact]
    public async Task AttachTransportAsync_DisposesPreviousTransport()
    {
        var settings = new AppSettings { SimulatorMode = true, BatteryPollSeconds = 60 };
        await using var session = new NothingDeviceSession(settings);
        var first = new TrackingTransport();
        var second = new TrackingTransport();

        session.AttachTransport(first);
        await session.AttachTransportAsync(second);

        Assert.True(first.Disposed);
        Assert.False(second.Disposed);
    }

    [Fact]
    public void FormatShortStatusError_CompactsBusyChannel()
    {
        var ex = new InvalidOperationException(
            "SPP channel is busy (Dual Connection / another app). Close Nothing X on your phone or toggle phone BT off briefly, then click Connect.");
        Assert.Equal("SPP channel busy · close phone app or retrying", NothingDeviceSession.FormatShortStatusError(ex));
    }

    [Fact]
    public async Task ConnectWithTransportAsync_SerializesAndDoesNotDisposeInFlight()
    {
        var settings = new AppSettings { SimulatorMode = true, BatteryPollSeconds = 60 };
        await using var session = new NothingDeviceSession(settings);
        var started = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var first = new TrackingTransport(onConnect: async () =>
        {
            started.TrySetResult();
            await release.Task;
        });
        var second = new TrackingTransport();
        var dev = new PairedDeviceInfo("dev:1", "CMF Buds Pro 2", "2C:BE:EE:79:93:CC", true, true, true);

        Task firstTask = session.ConnectWithTransportAsync(first, dev);
        await started.Task;
        Assert.True(session.IsConnecting);

        Task secondTask = session.ConnectWithTransportAsync(second, dev);
        await Task.Delay(60);
        // First transport must NOT be disposed while its ConnectAsync is still in flight.
        Assert.False(first.Disposed);

        release.TrySetResult();
        await Task.WhenAll(firstTask, secondTask);
        Assert.True(first.Disposed);
        Assert.False(second.Disposed);
        Assert.False(session.IsConnecting);
    }

    [Fact]
    public async Task RingAsync_ConfirmsViaFindState_AndRevertsWithoutAck()
    {
        var settings = new AppSettings { SimulatorMode = true, BatteryPollSeconds = 60 };
        await using var session = new NothingDeviceSession(settings);
        var sim = new SimulatedNothingDevice("cmf_buds_pro_2");
        session.AttachTransport(sim);
        await session.ConnectAsync(new PairedDeviceInfo("sim:cmf_buds_pro_2", "CMF Buds Pro 2", "AA:BB:CC:11:22:33", true, true, true));

        Assert.True(await session.RingAsync("left", true));
        Assert.True(session.State.IsRingingLeft);
        Assert.False(session.State.IsRingingRight);

        Assert.True(await session.RingAsync("right", true));
        Assert.True(session.State.IsRingingLeft);
        Assert.True(session.State.IsRingingRight);

        // Wait briefly for follow-up 0xC002 read to confirm both buds ringing
        await Task.Delay(350);
        Assert.True(session.State.IsRingingLeft);
        Assert.True(session.State.IsRingingRight);

        Assert.True(await session.RingAsync("left", false));
        Assert.False(session.State.IsRingingLeft);
        Assert.True(session.State.IsRingingRight);

        // Replace with silent transport that never ACKs; RingAsync must revert and return false.
        await session.AttachTransportAsync(new TrackingTransport(isConnected: true));
        Assert.False(await session.RingAsync("left", true));
        Assert.False(session.State.IsRingingLeft);
        Assert.Contains(session.GetLogs(), l => l.Direction == "WARN" && l.Summary.Contains("Ring command not acknowledged"));
    }

    [Fact]
    public async Task UpdateSettings_LaunchOnStartupFailure_DoesNotMutateSetting()
    {
        var settings = new AppSettings { LaunchOnStartup = false };
        await using var session = new NothingDeviceSession(settings);
        string tempDir = Path.Combine(Path.GetTempPath(), $"nothingx-test-{Guid.NewGuid():N}");
        try
        {
            var bridge = new AppBridgeHandler(
                session,
                settings,
                tempDir,
                _ => new TrackingTransport(),
                setStartupAction: _ => throw new InvalidOperationException("Registry denied"));

            var resp = await bridge.HandleAsync("""{"id":"1","action":"updateSettings","payload":{"launchOnStartup":true}}""");
            Assert.False(resp.Ok);
            Assert.Contains("Registry denied", resp.Error);
            Assert.False(settings.LaunchOnStartup);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task DisconnectAsync_ClearsBatteryState()
    {
        var settings = new AppSettings();
        await using var session = new NothingDeviceSession(settings);
        session.AttachTransport(new TrackingTransport(isConnected: true));
        session.State.IsConnected = true;
        session.State.Battery = new BatteryState(
            new BatteryUnit(85, false, true),
            new BatteryUnit(90, false, true),
            new BatteryUnit(60, true, true),
            BatteryUnit.Disconnected);

        await session.DisconnectAsync();

        Assert.False(session.State.IsConnected);
        Assert.Equal(BatteryState.Empty, session.State.Battery);
        Assert.Null(session.State.Battery.SingleBudInCaseHint);
    }

    private sealed class TrackingTransport : INothingTransport
    {
        private readonly Func<Task>? _onConnect;
        private readonly bool _isConnected;

        public TrackingTransport(Func<Task>? onConnect = null, bool isConnected = false)
        {
            _onConnect = onConnect;
            _isConnected = isConnected;
        }
        public bool Disposed { get; private set; }
        public bool IsConnected => _isConnected;
        public bool IsSimulated => true;
        public string? ConnectedDeviceId => null;
        public string? ConnectedDeviceName => null;
        public string? ConnectedMacAddress => null;

#pragma warning disable CS0067
        public event Action<byte[]>? BytesReceived;
        public event Action<string>? Disconnected;
        public event Action<string, string>? DiagnosticLog;
#pragma warning restore CS0067

        public Task<IReadOnlyList<PairedDeviceInfo>> DiscoverDevicesAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<PairedDeviceInfo>>([]);

        public Task ConnectAsync(PairedDeviceInfo device, CancellationToken ct = default)
            => _onConnect is not null ? _onConnect() : Task.CompletedTask;
        public Task DisconnectAsync() => Task.CompletedTask;
        public Task SendAsync(byte[] frame, CancellationToken ct = default) => Task.CompletedTask;

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}
