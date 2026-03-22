using Sts2McpBridge.Bridge;
using Sts2McpBridge.Protocol;

namespace Sts2McpBridge;

/// <summary>
/// Manages the WebSocket bridge lifecycle. Provides singleton access,
/// env-var configuration, automatic snapshot on connect, and
/// <see cref="RequestSnapshot"/> for Harmony patch hooks.
/// </summary>
public sealed class BridgeLifecycle
{
    public static readonly BridgeLifecycle Instance = new();

    private const string DefaultHost = "127.0.0.1";
    private const int DefaultPort = 47152;

    private readonly WebSocketBridgeClient client;
    private volatile bool started;
    private volatile bool connected;

    private BridgeLifecycle()
    {
        var host = Environment.GetEnvironmentVariable("STS2_BRIDGE_HOST") ?? DefaultHost;
        var portStr = Environment.GetEnvironmentVariable("STS2_BRIDGE_PORT");
        var port = int.TryParse(portStr, out var p) ? p : DefaultPort;

        var uri = new Uri($"ws://{host}:{port}");
        client = new WebSocketBridgeClient(uri);
        client.SetIntentDispatcher(new GameIntentDispatcher());
    }

    /// <summary>
    /// Starts the bridge connection on a background thread.
    /// Sends a live snapshot once connected.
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
                connected = true;
                await client.SendLogAsync("info", "Sts2McpBridge connected");
                if (ModEntry.HarmonyStatus != null)
                    await client.SendLogAsync("info", ModEntry.HarmonyStatus);
                await client.SendSnapshotAsync(SnapshotExtractor.Extract());
            }
            catch (Exception ex)
            {
                connected = false;
                Console.Error.WriteLine($"[Sts2McpBridge] Connection failed: {ex.Message}");
            }
        });
    }

    /// <summary>
    /// Extracts a snapshot on the calling thread (game thread) and sends it
    /// on a background thread. Called from Harmony postfix patches.
    /// Never throws — errors are logged and swallowed.
    /// </summary>
    // Diagnostic counter: incremented from Harmony patches
    public volatile int PrefixCallCount;

    public void RequestSnapshot()
    {
        Interlocked.Increment(ref PrefixCallCount);

        if (!connected)
        {
            // Log that we were called but not connected — send via fire-and-forget
            _ = Task.Run(async () =>
            {
                try { await client.SendLogAsync("warn", $"RequestSnapshot called but not connected (count={PrefixCallCount})"); }
                catch { /* swallow */ }
            });
            return;
        }

        try
        {
            var snapshot = SnapshotExtractor.Extract();

            // Fire-and-forget send on background thread
            _ = Task.Run(async () =>
            {
                try
                {
                    await client.SendLogAsync("debug", $"Sending snapshot v={snapshot.SnapshotVersion} (prefixCalls={PrefixCallCount})");
                    await client.SendSnapshotAsync(snapshot);
                }
                catch (Exception ex)
                {
                    try { await client.SendLogAsync("error", $"Failed to send snapshot: {ex.Message}"); }
                    catch { /* swallow */ }
                }
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(
                $"[Sts2McpBridge] Failed to extract snapshot: {ex.Message}");
        }
    }

    /// <summary>
    /// Stops the bridge connection. Called during mod unload if applicable.
    /// </summary>
    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        connected = false;
        await client.CloseAsync(cancellationToken);
    }
}
