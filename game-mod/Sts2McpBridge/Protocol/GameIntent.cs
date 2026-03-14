namespace Sts2McpBridge.Protocol;

public sealed record GameIntent(
    string ProtocolVersion,
    string? SessionId,
    int? SnapshotVersion,
    string Name,
    IReadOnlyDictionary<string, object?> Arguments);

public sealed record IntentResult(
    string ProtocolVersion,
    bool Accepted,
    string Status,
    string? Reason,
    int? SnapshotVersion,
    DateTimeOffset EmittedAt);
