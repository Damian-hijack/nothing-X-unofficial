using NothingX.Core.Protocol;

namespace NothingX.Core.Transport;

public interface INothingTransport : IAsyncDisposable
{
    bool IsConnected { get; }
    bool IsSimulated { get; }
    string? ConnectedDeviceId { get; }
    string? ConnectedDeviceName { get; }
    string? ConnectedMacAddress { get; }

    event Action<byte[]>? BytesReceived;
    event Action<string>? Disconnected;
    event Action<string, string>? DiagnosticLog; // (direction, message)

    Task<IReadOnlyList<PairedDeviceInfo>> DiscoverDevicesAsync(CancellationToken ct = default);
    Task ConnectAsync(PairedDeviceInfo device, CancellationToken ct = default);
    Task DisconnectAsync();
    Task SendAsync(byte[] frame, CancellationToken ct = default);
}
