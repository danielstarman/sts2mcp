using Sts2McpBridge.Bridge;
using Sts2McpBridge.Protocol;

namespace Sts2McpBridge;

/// <summary>
/// Manages the WebSocket bridge lifecycle. Replaces BridgeBootstrap with
/// singleton access, env-var configuration, and automatic snapshot send on connect.
/// </summary>
public sealed class BridgeLifecycle
{
    public static readonly BridgeLifecycle Instance = new();

    private const string DefaultHost = "127.0.0.1";
    private const int DefaultPort = 47152;

    private readonly WebSocketBridgeClient client;
    private volatile bool started;

    private BridgeLifecycle()
    {
        var host = Environment.GetEnvironmentVariable("STS2_BRIDGE_HOST") ?? DefaultHost;
        var portStr = Environment.GetEnvironmentVariable("STS2_BRIDGE_PORT");
        var port = int.TryParse(portStr, out var p) ? p : DefaultPort;

        var uri = new Uri($"ws://{host}:{port}");
        client = new WebSocketBridgeClient(uri);
    }

    /// <summary>
    /// Starts the bridge connection on a background thread.
    /// Sends a hardcoded MVP snapshot once connected.
    /// Safe to call multiple times — only the first call has effect.
    /// </summary>
    public void Start()
    {
        if (started) return;
        started = true;

        _ = Task.Run(async () =>
        {
            try
            {
                await client.ConnectAsync();
                await client.SendLogAsync("info", "Sts2McpBridge connected");
                await client.SendSnapshotAsync(HardcodedSnapshot.Create());
            }
            catch (Exception ex)
            {
                // Log to stderr — game console may pick this up.
                // In Milestone 2 we'll use Godot's GD.PrintErr.
                Console.Error.WriteLine($"[Sts2McpBridge] Connection failed: {ex.Message}");
            }
        });
    }

    /// <summary>
    /// Stops the bridge connection. Called during mod unload if applicable.
    /// </summary>
    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        await client.CloseAsync(cancellationToken);
    }
}
