using Sts2McpBridge.Protocol;

namespace Sts2McpBridge.Bridge;

public interface IIntentDispatcher
{
    Task<IntentResult> DispatchAsync(GameIntent intent, CancellationToken cancellationToken);
}

public sealed class PlaceholderIntentDispatcher : IIntentDispatcher
{
    public Task<IntentResult> DispatchAsync(GameIntent intent, CancellationToken cancellationToken)
    {
        var result = new IntentResult(
            ProtocolConstants.ProtocolVersion,
            false,
            "rejected",
            "Intent handling is not wired to game internals yet.",
            null,
            DateTimeOffset.UtcNow);

        return Task.FromResult(result);
    }
}
