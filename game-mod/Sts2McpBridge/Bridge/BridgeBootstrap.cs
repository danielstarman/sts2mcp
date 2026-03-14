using System.Net.WebSockets;

namespace Sts2McpBridge.Bridge;

public sealed class BridgeBootstrap
{
    private readonly WebSocketBridgeClient client;

    public BridgeBootstrap(Uri? bridgeUri = null)
    {
        client = new WebSocketBridgeClient(bridgeUri ?? new Uri("ws://127.0.0.1:47152"));
    }

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        return client.ConnectAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        return client.CloseAsync(cancellationToken);
    }

    public Task PublishSnapshotAsync(Protocol.GameSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        return client.SendSnapshotAsync(snapshot, cancellationToken);
    }

    public Task PublishLogAsync(string level, string message, CancellationToken cancellationToken = default)
    {
        return client.SendLogAsync(level, message, cancellationToken);
    }
}
