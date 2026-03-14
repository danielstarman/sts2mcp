namespace Sts2McpBridge.Protocol;

public sealed record HelloMessage(
    string Type,
    string ProtocolVersion,
    string SessionId,
    string ModVersion);

public sealed record SnapshotMessage(
    string Type,
    GameSnapshot Snapshot);

public sealed record IntentDispatchMessage(
    string Type,
    string RequestId,
    GameIntent Intent);

public sealed record IntentResultMessage(
    string Type,
    string RequestId,
    IntentResult Result);

public sealed record LogMessage(
    string Type,
    string Level,
    string Message,
    DateTimeOffset At);
