namespace Sts2McpBridge.Protocol;

public static class ProtocolConstants
{
    public const string ProtocolVersion = "0.1.0";
}

public sealed record ScreenState(
    string Kind,
    string Label,
    bool CanProgress);

public sealed record PlayerState(
    string ClassId,
    string Name,
    int CurrentHealth,
    int MaxHealth,
    int Gold,
    int Energy,
    int Block,
    IReadOnlyList<string> Relics,
    IReadOnlyList<string> Potions);

public sealed record EntityState(
    string Id,
    string Name,
    int CurrentHealth,
    int MaxHealth,
    int Block,
    IReadOnlyList<string> Intents,
    IReadOnlyList<string> Statuses);

public sealed record CardView(
    string InstanceId,
    string CardId,
    string Name,
    string Zone,
    int Cost,
    bool Upgraded,
    bool Playable,
    IReadOnlyList<string> Targets);

public sealed record CombatState(
    int Turn,
    string Phase,
    EntityState Player,
    IReadOnlyList<EntityState> Enemies,
    IReadOnlyList<CardView> Cards);

public sealed record ChoiceState(
    string Id,
    string Label,
    string Kind,
    IReadOnlyDictionary<string, object?> Metadata);

public sealed record ActionParameter(
    string Name,
    string Type,
    bool Required,
    string Description);

public sealed record AvailableAction(
    string Name,
    string Description,
    bool RequiresSnapshotVersion,
    IReadOnlyList<ActionParameter> Parameters);

public sealed record GameSnapshot(
    string ProtocolVersion,
    string SessionId,
    string? RunId,
    int SnapshotVersion,
    DateTimeOffset ConnectedAt,
    DateTimeOffset UpdatedAt,
    ScreenState Screen,
    PlayerState? Player,
    CombatState? Combat,
    IReadOnlyList<ChoiceState> Choices,
    IReadOnlyList<AvailableAction> AvailableActions,
    IReadOnlyDictionary<string, object?> Annotations);
