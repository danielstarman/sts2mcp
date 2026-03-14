namespace Sts2McpBridge.Protocol;

/// <summary>
/// Produces a minimal valid GameSnapshot for the menu screen.
/// Used in Milestone 1 to prove the full communication loop
/// (AI Agent -> MCP Server -> WebSocket -> Game Mod) without
/// needing any real game state extraction.
/// </summary>
public static class HardcodedSnapshot
{
    private static int version;
    private static readonly string SessionId = Guid.NewGuid().ToString("D");
    private static readonly DateTimeOffset ConnectedAt = DateTimeOffset.UtcNow;

    /// <summary>
    /// Creates a menu-screen snapshot with an incrementing snapshotVersion.
    /// </summary>
    public static GameSnapshot Create()
    {
        return new GameSnapshot(
            ProtocolVersion: ProtocolConstants.ProtocolVersion,
            SessionId: SessionId,
            RunId: null,
            SnapshotVersion: Interlocked.Increment(ref version),
            ConnectedAt: ConnectedAt,
            UpdatedAt: DateTimeOffset.UtcNow,
            Screen: new ScreenState("menu", "Main Menu", false),
            Player: null,
            Combat: null,
            Choices: Array.Empty<ChoiceState>(),
            AvailableActions: Array.Empty<AvailableAction>(),
            Annotations: new Dictionary<string, object?>());
    }
}
