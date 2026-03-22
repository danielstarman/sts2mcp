using System.Reflection;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.Rooms;
using Sts2McpBridge.Protocol;
using GameCombatState = MegaCrit.Sts2.Core.Combat.CombatState;

namespace Sts2McpBridge;

/// <summary>
/// Reads live game state from STS2 singletons and produces a <see cref="GameSnapshot"/> DTO.
/// All public methods are safe to call from the game thread — exceptions are caught internally
/// and result in degraded snapshots rather than crashes.
/// </summary>
public static class SnapshotExtractor
{
    private static int snapshotVersion;

    /// <summary>
    /// The current snapshot version counter. Used by <see cref="GameIntentDispatcher"/>
    /// to include in intent results so the server knows which snapshot was current.
    /// </summary>
    public static int CurrentVersion => Volatile.Read(ref snapshotVersion);

    private static readonly string SessionId = Guid.NewGuid().ToString("D");
    private static readonly DateTimeOffset ConnectedAt = DateTimeOffset.UtcNow;

    // Reflection accessor for RunManager.State (private property)
    private static readonly PropertyInfo? RunManagerStateProp =
        typeof(RunManager).GetProperty("State", BindingFlags.NonPublic | BindingFlags.Instance);

    private static IRunState? GetRunState(RunManager runManager)
    {
        try { return RunManagerStateProp?.GetValue(runManager) as IRunState; }
        catch { return null; }
    }

    // ── Available-action definitions (allocated once) ───────────────────

    private static readonly AvailableAction ActionStartRun = new(
        "start_run", "Start a new run with a character",
        RequiresSnapshotVersion: false,
        new ActionParameter[] {
            new("characterId", "string", true, "Character ID to start the run with")
        });

    private static readonly AvailableAction ActionOpenScreen = new(
        "open_screen", "Open a game screen (deck, settings, etc.)",
        RequiresSnapshotVersion: false,
        new ActionParameter[] {
            new("screenId", "string", true, "Screen to open")
        });

    private static readonly AvailableAction ActionPlayCard = new(
        "play_card", "Play a card from your hand",
        RequiresSnapshotVersion: true,
        new ActionParameter[] {
            new("instanceId", "string", true, "Instance ID of the card to play"),
            new("targetId", "string", false, "Entity ID of the target (for targeted cards)")
        });

    private static readonly AvailableAction ActionEndTurn = new(
        "end_turn", "End the current turn",
        RequiresSnapshotVersion: true,
        Array.Empty<ActionParameter>());

    private static readonly AvailableAction ActionUsePotion = new(
        "use_potion", "Use a potion",
        RequiresSnapshotVersion: true,
        new ActionParameter[] {
            new("potionId", "string", true, "ID of the potion to use"),
            new("targetId", "string", false, "Entity ID of the target (for targeted potions)")
        });

    private static readonly AvailableAction ActionSelectMapNode = new(
        "select_map_node", "Select a node on the map",
        RequiresSnapshotVersion: false,
        new ActionParameter[] {
            new("nodeId", "string", true, "ID of the map node to select")
        });

    private static readonly AvailableAction ActionChooseReward = new(
        "choose_reward", "Choose a reward",
        RequiresSnapshotVersion: true,
        new ActionParameter[] {
            new("rewardIndex", "number", true, "Index of the reward to choose")
        });

    private static readonly AvailableAction ActionProceed = new(
        "proceed", "Proceed to the next screen",
        RequiresSnapshotVersion: false,
        Array.Empty<ActionParameter>());

    private static readonly AvailableAction ActionBuyItem = new(
        "buy_item", "Buy an item from the shop",
        RequiresSnapshotVersion: true,
        new ActionParameter[] {
            new("itemId", "string", true, "ID of the item to buy")
        });

    private static readonly AvailableAction ActionMakeEventChoice = new(
        "make_event_choice", "Make a choice in an event",
        RequiresSnapshotVersion: true,
        new ActionParameter[] {
            new("choiceIndex", "number", true, "Index of the choice to make")
        });

    private static readonly AvailableAction ActionSaveAndQuit = new(
        "save_and_quit", "Save and quit the current run",
        RequiresSnapshotVersion: false,
        Array.Empty<ActionParameter>());

    // ── Pre-built action lists per screen ───────────────────────────────

    private static readonly IReadOnlyList<AvailableAction> MenuActions = new[] {
        ActionStartRun, ActionOpenScreen
    };

    private static readonly IReadOnlyList<AvailableAction> CombatPlayerActions = new[] {
        ActionPlayCard, ActionEndTurn, ActionUsePotion
    };

    private static readonly IReadOnlyList<AvailableAction> EmptyActions =
        Array.Empty<AvailableAction>();

    private static readonly IReadOnlyList<AvailableAction> MapActions = new[] {
        ActionSelectMapNode, ActionOpenScreen, ActionSaveAndQuit
    };

    private static readonly IReadOnlyList<AvailableAction> RewardActions = new[] {
        ActionChooseReward, ActionProceed, ActionOpenScreen
    };

    private static readonly IReadOnlyList<AvailableAction> ShopActions = new[] {
        ActionBuyItem, ActionProceed, ActionOpenScreen
    };

    private static readonly IReadOnlyList<AvailableAction> EventActions = new[] {
        ActionMakeEventChoice
    };

    private static readonly IReadOnlyList<AvailableAction> RestActions = new[] {
        ActionMakeEventChoice, ActionProceed
    };

    private static readonly IReadOnlyList<AvailableAction> RunCompleteActions = new[] {
        ActionProceed
    };

    // ── Main entry point ────────────────────────────────────────────────

    /// <summary>
    /// Builds a complete snapshot of the current game state.
    /// Must be called on the game thread so that singleton access is safe.
    /// Never throws — returns a degraded "unknown" snapshot on failure.
    /// </summary>
    public static GameSnapshot Extract()
    {
        try
        {
            return ExtractCore();
        }
        catch (Exception ex)
        {
            // Catastrophic fallback — return a minimal snapshot so the
            // agent at least knows something went wrong.
            return new GameSnapshot(
                ProtocolVersion: ProtocolConstants.ProtocolVersion,
                SessionId: SessionId,
                RunId: null,
                SnapshotVersion: Interlocked.Increment(ref snapshotVersion),
                ConnectedAt: ConnectedAt,
                UpdatedAt: DateTimeOffset.UtcNow,
                Screen: new ScreenState("unknown", "Error", false),
                Player: null,
                Combat: null,
                Choices: Array.Empty<ChoiceState>(),
                AvailableActions: EmptyActions,
                Annotations: new Dictionary<string, object?> {
                    ["error"] = $"Snapshot extraction failed: {ex.Message}"
                });
        }
    }

    // ── Core extraction logic ───────────────────────────────────────────

    private static GameSnapshot ExtractCore()
    {
        var runManager = RunManager.Instance;
        var combatManager = CombatManager.Instance;

        // Determine if a run is active
        bool hasRun = runManager != null && runManager.IsInProgress;
        bool isGameOver = runManager?.IsGameOver ?? false;
        IRunState? runState = hasRun ? GetRunState(runManager!) : null;

        // Determine if combat is active
        bool inCombat = combatManager != null && combatManager.IsInProgress;
        GameCombatState? gameCombatState = null;
        if (inCombat)
        {
            try { gameCombatState = combatManager!.DebugOnlyGetState(); }
            catch { /* combat state unavailable */ }
        }

        // Screen detection
        var (screenKind, screenLabel) = DetectScreen(hasRun, isGameOver, inCombat, runState);
        bool canProgress = screenKind is "reward" or "shop" or "rest" or "run_complete";
        var screen = new ScreenState(screenKind, screenLabel, canProgress);

        // Player extraction
        PlayerState? player = null;
        if (hasRun && runState != null)
        {
            player = ExtractPlayer(runState, inCombat, gameCombatState);
        }

        // Combat extraction
        Protocol.CombatState? combat = null;
        if (inCombat && gameCombatState != null && hasRun && runState != null)
        {
            combat = ExtractCombat(gameCombatState, runState, combatManager!);
        }

        // Available actions
        string combatPhase = combat?.Phase ?? "";
        var availableActions = GetAvailableActions(screenKind, combatPhase);

        return new GameSnapshot(
            ProtocolVersion: ProtocolConstants.ProtocolVersion,
            SessionId: SessionId,
            RunId: hasRun ? SessionId : null,
            SnapshotVersion: Interlocked.Increment(ref snapshotVersion),
            ConnectedAt: ConnectedAt,
            UpdatedAt: DateTimeOffset.UtcNow,
            Screen: screen,
            Player: player,
            Combat: combat,
            Choices: Array.Empty<ChoiceState>(),
            AvailableActions: availableActions,
            Annotations: new Dictionary<string, object?>());
    }

    // ── Screen detection ────────────────────────────────────────────────

    private static (string kind, string label) DetectScreen(
        bool hasRun, bool isGameOver, bool inCombat, IRunState? runState)
    {
        if (!hasRun)
            return ("menu", "Main Menu");

        if (isGameOver)
            return ("run_complete", "Run Complete");

        if (inCombat)
        {
            // Try to differentiate combat types from room type
            try
            {
                var room = runState?.CurrentRoom;
                if (room != null)
                {
                    return room.RoomType switch
                    {
                        RoomType.Elite => ("combat", "Elite Combat"),
                        RoomType.Boss => ("combat", "Boss Combat"),
                        _ => ("combat", "Combat"),
                    };
                }
            }
            catch { /* fall through */ }

            return ("combat", "Combat");
        }

        // Non-combat room types
        try
        {
            var room = runState?.CurrentRoom;
            if (room != null)
            {
                return room.RoomType switch
                {
                    RoomType.Monster or RoomType.Elite or RoomType.Boss
                        => ("combat", "Combat"),
                    RoomType.Shop => ("shop", "Shop"),
                    RoomType.Event => ("event", "Event"),
                    RoomType.RestSite => ("rest", "Rest Site"),
                    RoomType.Treasure => ("reward", "Reward"),
                    RoomType.Map => ("map", "Map"),
                    _ => ("map", "Map"),
                };
            }
        }
        catch { /* fall through */ }

        return ("map", "Map");
    }

    // ── Player extraction ───────────────────────────────────────────────

    private static PlayerState? ExtractPlayer(IRunState runState, bool inCombat,
        GameCombatState? gameCombatState)
    {
        try
        {
            var players = runState.Players;
            if (players == null || players.Count == 0)
                return null;

            var player = players[0];
            if (player == null)
                return null;

            string classId = "unknown";
            string name = "Unknown";
            try
            {
                classId = player.Character.Id.Entry?.ToLowerInvariant() ?? "unknown";
                name = player.Character.Id.Entry ?? "Unknown";
            }
            catch { /* use defaults */ }

            int currentHp = 0, maxHp = 1, block = 0;
            try
            {
                var creature = player.Creature;
                if (creature != null)
                {
                    currentHp = creature.CurrentHp;
                    maxHp = Math.Max(1, creature.MaxHp);
                    block = creature.Block;
                }
            }
            catch { /* use defaults */ }

            int gold = 0;
            try { gold = player.Gold; }
            catch { /* use default */ }

            int energy = 0;
            try
            {
                if (inCombat && player.PlayerCombatState != null)
                    energy = player.PlayerCombatState.Energy;
                else
                    energy = player.MaxEnergy;
            }
            catch { /* use default */ }

            var relics = ExtractRelics(player);
            var potions = ExtractPotions(player);

            return new PlayerState(classId, name, currentHp, maxHp, gold, energy, block,
                relics, potions);
        }
        catch
        {
            return null;
        }
    }

    private static IReadOnlyList<string> ExtractRelics(Player player)
    {
        try
        {
            var relics = player.Relics;
            if (relics == null || relics.Count == 0)
                return Array.Empty<string>();

            var result = new List<string>(relics.Count);
            foreach (var relic in relics)
            {
                try
                {
                    var entry = relic?.Id.Entry;
                    if (entry != null)
                        result.Add(entry);
                }
                catch { /* skip relic */ }
            }
            return result;
        }
        catch { return Array.Empty<string>(); }
    }

    private static IReadOnlyList<string> ExtractPotions(Player player)
    {
        try
        {
            var slots = player.PotionSlots;
            if (slots == null || slots.Count == 0)
                return Array.Empty<string>();

            var result = new List<string>(slots.Count);
            foreach (var potion in slots)
            {
                try
                {
                    if (potion != null)
                    {
                        var entry = potion.Id.Entry;
                        if (entry != null)
                            result.Add(entry);
                    }
                }
                catch { /* skip slot */ }
            }
            return result;
        }
        catch { return Array.Empty<string>(); }
    }

    // ── Combat extraction ───────────────────────────────────────────────

    private static Protocol.CombatState? ExtractCombat(
        GameCombatState gameCombatState, IRunState runState, CombatManager combatManager)
    {
        try
        {
            int turn = 1;
            try { turn = Math.Max(1, gameCombatState.RoundNumber); }
            catch { /* use default */ }

            string phase = DetectCombatPhase(gameCombatState, combatManager);
            var playerEntity = ExtractPlayerEntity(runState);
            var enemies = ExtractEnemies(gameCombatState);
            var cards = ExtractCards(runState, gameCombatState);

            return new Protocol.CombatState(turn, phase, playerEntity, enemies, cards);
        }
        catch
        {
            return null;
        }
    }

    private static string DetectCombatPhase(GameCombatState gameCombatState,
        CombatManager combatManager)
    {
        try
        {
            var side = gameCombatState.CurrentSide;
            if (side == CombatSide.Player)
                return "player_turn";
            if (side == CombatSide.Enemy)
                return "enemy_turn";
        }
        catch { /* fall through */ }

        return "resolving";
    }

    // ── Entity extraction ───────────────────────────────────────────────

    private static EntityState ExtractPlayerEntity(IRunState runState)
    {
        try
        {
            var player = runState.Players[0];
            var creature = player.Creature;

            var statuses = ExtractStatuses(creature);

            return new EntityState(
                Id: "player",
                Name: player.Character.Id.Entry ?? "Player",
                CurrentHealth: creature.CurrentHp,
                MaxHealth: Math.Max(1, creature.MaxHp),
                Block: creature.Block,
                Intents: Array.Empty<string>(),
                Statuses: statuses);
        }
        catch
        {
            // Minimal fallback entity
            return new EntityState("player", "Player", 0, 1, 0,
                Array.Empty<string>(), Array.Empty<string>());
        }
    }

    private static IReadOnlyList<EntityState> ExtractEnemies(GameCombatState gameCombatState)
    {
        try
        {
            var enemies = gameCombatState.Enemies;
            if (enemies == null || enemies.Count == 0)
                return Array.Empty<EntityState>();

            var result = new List<EntityState>();
            for (int i = 0; i < enemies.Count; i++)
            {
                try
                {
                    var creature = enemies[i];
                    if (creature == null || !creature.IsAlive)
                        continue;

                    string monsterId = "unknown";
                    try { monsterId = creature.Monster?.Id.Entry?.ToLowerInvariant() ?? "unknown"; }
                    catch { /* use default */ }

                    string entityId = $"{monsterId}-{i + 1}";
                    string name = creature.Monster?.Id.Entry ?? "Unknown";

                    var intents = ExtractIntents(creature, gameCombatState);
                    var statuses = ExtractStatuses(creature);

                    result.Add(new EntityState(
                        Id: entityId,
                        Name: name,
                        CurrentHealth: creature.CurrentHp,
                        MaxHealth: Math.Max(1, creature.MaxHp),
                        Block: creature.Block,
                        Intents: intents,
                        Statuses: statuses));
                }
                catch { /* skip enemy */ }
            }
            return result;
        }
        catch { return Array.Empty<EntityState>(); }
    }

    private static IReadOnlyList<string> ExtractIntents(Creature creature,
        GameCombatState gameCombatState)
    {
        try
        {
            var nextMove = creature.Monster?.NextMove;
            if (nextMove == null)
                return Array.Empty<string>();

            var intents = nextMove.Intents;
            if (intents == null || intents.Count == 0)
                return Array.Empty<string>();

            var result = new List<string>(intents.Count);
            foreach (var intent in intents)
            {
                try
                {
                    string formatted = FormatIntent(intent, gameCombatState, creature);
                    result.Add(formatted);
                }
                catch { /* skip intent */ }
            }
            return result;
        }
        catch { return Array.Empty<string>(); }
    }

    private static string FormatIntent(AbstractIntent intent, GameCombatState gameCombatState,
        Creature enemy)
    {
        try
        {
            var intentType = intent.IntentType;

            if (intentType == IntentType.Attack && intent is AttackIntent attackIntent)
            {
                try
                {
                    var playerCreatures = gameCombatState.PlayerCreatures;
                    int damage = attackIntent.GetTotalDamage(playerCreatures, enemy);
                    return $"attack:{damage}";
                }
                catch
                {
                    return "attack:?";
                }
            }

            return intentType switch
            {
                IntentType.Attack => "attack:?",
                IntentType.Defend => "defend",
                IntentType.Buff => "buff",
                IntentType.Debuff => "debuff",
                IntentType.Heal => "heal",
                _ => intentType.ToString().ToLowerInvariant(),
            };
        }
        catch
        {
            return "unknown";
        }
    }

    private static IReadOnlyList<string> ExtractStatuses(Creature creature)
    {
        try
        {
            var powers = creature.Powers;
            if (powers == null || powers.Count == 0)
                return Array.Empty<string>();

            var result = new List<string>(powers.Count);
            foreach (var power in powers)
            {
                try
                {
                    var id = power?.Id.Entry;
                    if (id == null) continue;

                    int amount = power!.Amount;
                    result.Add(amount != 0 ? $"{id}:{amount}" : id);
                }
                catch { /* skip power */ }
            }
            return result;
        }
        catch { return Array.Empty<string>(); }
    }

    // ── Card extraction ─────────────────────────────────────────────────

    private static IReadOnlyList<CardView> ExtractCards(IRunState runState,
        GameCombatState gameCombatState)
    {
        try
        {
            var player = runState.Players[0];
            var pcs = player.PlayerCombatState;
            if (pcs == null)
                return Array.Empty<CardView>();

            var result = new List<CardView>();

            // Collect alive enemy IDs for target resolution
            var aliveEnemyIds = GetAliveEnemyIds(gameCombatState);

            ExtractPile(pcs.Hand, "hand", true, aliveEnemyIds, result);
            ExtractPile(pcs.DrawPile, "draw", false, aliveEnemyIds, result);
            ExtractPile(pcs.DiscardPile, "discard", false, aliveEnemyIds, result);
            ExtractPile(pcs.ExhaustPile, "exhaust", false, aliveEnemyIds, result);

            return result;
        }
        catch { return Array.Empty<CardView>(); }
    }

    private static List<string> GetAliveEnemyIds(GameCombatState gameCombatState)
    {
        var ids = new List<string>();
        try
        {
            var enemies = gameCombatState.Enemies;
            if (enemies == null) return ids;

            for (int i = 0; i < enemies.Count; i++)
            {
                try
                {
                    var creature = enemies[i];
                    if (creature != null && creature.IsAlive)
                    {
                        string monsterId = creature.Monster?.Id.Entry?.ToLowerInvariant() ?? "unknown";
                        ids.Add($"{monsterId}-{i + 1}");
                    }
                }
                catch { /* skip */ }
            }
        }
        catch { /* return empty */ }
        return ids;
    }

    private static void ExtractPile(CardPile? pile, string zone, bool isHand,
        List<string> aliveEnemyIds, List<CardView> result)
    {
        try
        {
            if (pile == null) return;

            var cards = pile.Cards;
            if (cards == null) return;

            foreach (var card in cards)
            {
                try
                {
                    var view = ExtractCard(card, zone, isHand, aliveEnemyIds);
                    if (view != null)
                        result.Add(view);
                }
                catch { /* skip card */ }
            }
        }
        catch { /* skip pile */ }
    }

    private static CardView? ExtractCard(CardModel card, string zone, bool isHand,
        List<string> aliveEnemyIds)
    {
        try
        {
            string instanceId = $"card-{card.GetHashCode()}";

            string cardId = "unknown";
            try { cardId = card.Id.Entry ?? "unknown"; }
            catch { /* use default */ }

            string name = cardId;
            try { name = card.Title ?? cardId; }
            catch { /* use cardId as fallback */ }

            int cost = 0;
            try { cost = card.EnergyCost.GetWithModifiers(CostModifiers.All); }
            catch
            {
                // Fallback: try simpler cost access if modifiers don't work
                try { cost = card.EnergyCost.GetWithModifiers(0); }
                catch { /* use 0 */ }
            }

            bool upgraded = false;
            try { upgraded = card.IsUpgraded; }
            catch { /* use default */ }

            bool playable = false;
            if (isHand)
            {
                try { playable = card.CanPlay(); }
                catch { /* use default */ }
            }

            var targets = Array.Empty<string>();
            if (isHand && playable)
            {
                try
                {
                    targets = ResolveTargets(card, aliveEnemyIds);
                }
                catch { /* no targets */ }
            }

            return new CardView(instanceId, cardId, name, zone, cost, upgraded, playable, targets);
        }
        catch
        {
            return null;
        }
    }

    private static string[] ResolveTargets(CardModel card, List<string> aliveEnemyIds)
    {
        try
        {
            // Only single-target cards need explicit target list
            var targetType = card.TargetType;
            if (targetType == TargetType.AnyEnemy)
            {
                return aliveEnemyIds.ToArray();
            }
        }
        catch { /* return empty */ }

        return Array.Empty<string>();
    }

    // ── Available actions ───────────────────────────────────────────────

    private static IReadOnlyList<AvailableAction> GetAvailableActions(
        string screenKind, string combatPhase)
    {
        return screenKind switch
        {
            "menu" => MenuActions,
            "combat" => combatPhase == "player_turn" ? CombatPlayerActions : EmptyActions,
            "map" => MapActions,
            "reward" => RewardActions,
            "shop" => ShopActions,
            "event" => EventActions,
            "rest" => RestActions,
            "run_complete" => RunCompleteActions,
            _ => EmptyActions,
        };
    }
}
