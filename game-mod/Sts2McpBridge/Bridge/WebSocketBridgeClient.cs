using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Sts2McpBridge.Protocol;

namespace Sts2McpBridge.Bridge;

public sealed class WebSocketBridgeClient
{
    private readonly Uri bridgeUri;
    private ClientWebSocket? socket;
    private readonly JsonSerializerOptions jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new UtcDateTimeOffsetConverter() }
    };

    private IIntentDispatcher dispatcher = new PlaceholderIntentDispatcher();
    private string sessionId = Guid.NewGuid().ToString("D");
    private int receiveLoopStarted;

    public WebSocketBridgeClient(Uri bridgeUri)
    {
        this.bridgeUri = bridgeUri;
    }

    public void SetIntentDispatcher(IIntentDispatcher intentDispatcher)
    {
        dispatcher = intentDispatcher;
    }

    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        if (socket?.State == WebSocketState.Open)
        {
            return;
        }

        // Create a fresh socket — ClientWebSocket instances can't be reused after close.
        socket = new ClientWebSocket();
        receiveLoopStarted = 0;

        await socket.ConnectAsync(bridgeUri, cancellationToken);
        await SendAsync(new HelloMessage("hello", ProtocolConstants.ProtocolVersion, sessionId, "0.1.0"), cancellationToken);

        if (Interlocked.Exchange(ref receiveLoopStarted, 1) == 0)
        {
            _ = Task.Run(() => ReceiveLoopAsync());
        }
    }

    public async Task CloseAsync(CancellationToken cancellationToken = default)
    {
        if (socket?.State is WebSocketState.Open or WebSocketState.CloseReceived)
        {
            await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "shutdown", cancellationToken);
        }
    }

    public Task SendSnapshotAsync(GameSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        return SendAsync(new SnapshotMessage("snapshot", snapshot), cancellationToken);
    }

    public Task SendLogAsync(string level, string message, CancellationToken cancellationToken = default)
    {
        return SendAsync(new LogMessage("log", level, message, DateTimeOffset.UtcNow), cancellationToken);
    }

    private async Task ReceiveLoopAsync()
    {
        var buffer = new byte[64 * 1024];

        while (socket?.State == WebSocketState.Open)
        {
            ValueWebSocketReceiveResult result;
            var offset = 0;

            do
            {
                result = await socket.ReceiveAsync(buffer.AsMemory(offset), CancellationToken.None);
                offset += result.Count;
            }
            while (!result.EndOfMessage && result.MessageType == WebSocketMessageType.Text);

            if (result.MessageType == WebSocketMessageType.Close)
            {
                return;
            }

            var raw = Encoding.UTF8.GetString(buffer, 0, offset);
            await HandleServerMessageAsync(raw);
        }
    }

    private async Task HandleServerMessageAsync(string rawMessage)
    {
        var envelope = JsonSerializer.Deserialize<BridgeEnvelope>(rawMessage, jsonOptions);
        if (envelope?.Type != "dispatch_intent")
        {
            return;
        }

        var dispatch = JsonSerializer.Deserialize<IntentDispatchMessage>(rawMessage, jsonOptions);
        if (dispatch is null)
        {
            return;
        }

        var result = await dispatcher.DispatchAsync(dispatch.Intent, CancellationToken.None);
        await SendAsync(new IntentResultMessage("intent_result", dispatch.RequestId, result), CancellationToken.None);
    }

    private Task SendAsync<TMessage>(TMessage message, CancellationToken cancellationToken)
    {
        if (socket is null)
        {
            throw new InvalidOperationException("WebSocket is not connected.");
        }

        var json = JsonSerializer.Serialize(message, jsonOptions);
        var payload = Encoding.UTF8.GetBytes(json);
        return socket.SendAsync(payload, WebSocketMessageType.Text, true, cancellationToken);
    }

    private sealed record BridgeEnvelope(string Type);
}
