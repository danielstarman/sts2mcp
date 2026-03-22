using System.Reflection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using Sts2McpBridge.Bridge;
using Sts2McpBridge.Protocol;
using GameCombatState = MegaCrit.Sts2.Core.Combat.CombatState;

namespace Sts2McpBridge;

/// <summary>
/// Routes incoming intents from the MCP server to real game actions.
/// Handles <c>play_card</c>, <c>end_turn</c>, and <c>use_potion</c>.
/// All other intents are rejected with "not yet implemented".
///
/// Every handler is defensively coded — exceptions are caught and returned
/// as rejected results rather than being thrown up to the caller.
/// </summary>
public sealed class GameIntentDispatcher : IIntentDispatcher
{
    // Reflection accessor for RunManager.State (private property) — same pattern as SnapshotExtractor
    private static readonly PropertyInfo? RunManagerStateProp =
        typeof(RunManager).GetProperty("State", BindingFlags.NonPublic | BindingFlags.Instance);

    public async Task<IntentResult> DispatchAsync(GameIntent intent, CancellationToken cancellationToken)
    {
        try
        {
            return intent.Name switch
            {
                "play_card" => await HandlePlayCardAsync(intent),
                "end_turn" => await Task.FromResult(HandleEndTurn(intent)),
                "use_potion" => await Task.FromResult(HandleUsePotion(intent)),
                _ => Rejected($"Intent '{intent.Name}' is not yet implemented.")
            };
        }
        catch (Exception ex)
        {
            return Rejected($"Unhandled error dispatching intent '{intent.Name}': {ex.Message}");
        }
    }

    // ── play_card ────────────────────────────────────────────────────

    private async Task<IntentResult> HandlePlayCardAsync(GameIntent intent)
    {
        try
        {
            var instanceId = GetStringArg(intent, "instanceId");
            if (string.IsNullOrEmpty(instanceId))
                return Rejected("Missing required argument 'instanceId'.");

            var (player, pcs, combatState, error) = GetCombatContext();
            if (error != null)
                return Rejected(error);

            // Resolve the card from protocol ID
            var card = ResolveCard(instanceId!, pcs!);
            if (card == null)
                return Rejected($"Card '{instanceId}' not found in any pile.");

            // Check the card is in hand
            bool inHand = false;
            try
            {
                foreach (var c in pcs!.Hand.Cards)
                {
                    if (ReferenceEquals(c, card)) { inHand = true; break; }
                }
            }
            catch { /* fall through to rejection */ }

            if (!inHand)
                return Rejected($"Card '{instanceId}' is not in hand.");

            // Check playability
            try
            {
                if (!card.CanPlay())
                    return Rejected($"Card '{instanceId}' cannot be played right now (insufficient energy or unplayable).");
            }
            catch { /* proceed optimistically if CanPlay throws */ }

            // Resolve optional target
            Creature? target = null;
            var targetId = GetStringArg(intent, "targetId");
            if (!string.IsNullOrEmpty(targetId))
            {
                target = ResolveEnemy(targetId!, combatState!);
                if (target == null)
                    return Rejected($"Target '{targetId}' not found or not alive.");
            }

            // Execute the action and wait for it to complete
            try
            {
                var action = new PlayCardAction(card, target);
                RunManager.Instance.ActionQueueSynchronizer.RequestEnqueue(action);

                // Wait for the action to finish executing before returning.
                // This prevents the caller from sending the next card play
                // before this one's effects (damage, block) have resolved.
                await action.CompletionTask.WaitAsync(TimeSpan.FromSeconds(10));
            }
            catch (TimeoutException)
            {
                return Accepted($"Playing card '{card.Id.Entry ?? instanceId}' (timed out waiting for completion).");
            }
            catch (Exception ex)
            {
                return Rejected($"Failed to execute PlayCardAction: {ex.Message}");
            }

            return Accepted($"Playing card '{card.Id.Entry ?? instanceId}'.");
        }
        catch (Exception ex)
        {
            return Rejected($"play_card failed: {ex.Message}");
        }
    }

    // ── end_turn ─────────────────────────────────────────────────────

    private IntentResult HandleEndTurn(GameIntent intent)
    {
        try
        {
            var (player, pcs, combatState, error) = GetCombatContext();
            if (error != null)
                return Rejected(error);

            try
            {
                var combatManager = CombatManager.Instance;
                if (!combatManager.IsPlayPhase)
                    return Rejected("Cannot end turn — not in play phase.");

                int round = combatState!.RoundNumber;
                var action = new EndPlayerTurnAction(player!, round);
                RunManager.Instance.ActionQueueSynchronizer.RequestEnqueue(action);
            }
            catch (Exception ex)
            {
                return Rejected($"Failed to execute EndPlayerTurnAction: {ex.Message}");
            }

            return Accepted("Ending turn.");
        }
        catch (Exception ex)
        {
            return Rejected($"end_turn failed: {ex.Message}");
        }
    }

    // ── use_potion ───────────────────────────────────────────────────

    private IntentResult HandleUsePotion(GameIntent intent)
    {
        try
        {
            var potionId = GetStringArg(intent, "potionId");
            if (string.IsNullOrEmpty(potionId))
                return Rejected("Missing required argument 'potionId'.");

            var (player, pcs, combatState, error) = GetCombatContext();
            if (error != null)
                return Rejected(error);

            // Resolve the potion
            var potion = ResolvePotion(potionId!, player!);
            if (potion == null)
                return Rejected($"Potion '{potionId}' not found in player's potion slots.");

            // Resolve optional target
            Creature? target = null;
            var targetId = GetStringArg(intent, "targetId");
            if (!string.IsNullOrEmpty(targetId))
            {
                target = ResolveEnemy(targetId!, combatState!);
                if (target == null)
                    return Rejected($"Target '{targetId}' not found or not alive.");
            }

            // Execute the action
            try
            {
                bool inCombat = CombatManager.Instance?.IsInProgress ?? false;
                var action = new UsePotionAction(potion, target, inCombat);
                RunManager.Instance.ActionQueueSynchronizer.RequestEnqueue(action);
            }
            catch (Exception ex)
            {
                return Rejected($"Failed to execute UsePotionAction: {ex.Message}");
            }

            return Accepted($"Using potion '{potion.Id.Entry ?? potionId}'.");
        }
        catch (Exception ex)
        {
            return Rejected($"use_potion failed: {ex.Message}");
        }
    }

    // ── ID Resolution ────────────────────────────────────────────────

    /// <summary>
    /// Resolves a protocol card ID (e.g. "card-12345678") back to a CardModel
    /// by matching GetHashCode() across all card piles.
    /// </summary>
    private static CardModel? ResolveCard(string instanceId, PlayerCombatState pcs)
    {
        if (!instanceId.StartsWith("card-"))
            return null;
        if (!int.TryParse(instanceId.AsSpan(5), out int hash))
            return null;

        try
        {
            foreach (var pile in new[] { pcs.Hand, pcs.DrawPile, pcs.DiscardPile, pcs.ExhaustPile })
            {
                if (pile == null) continue;
                try
                {
                    foreach (var card in pile.Cards)
                    {
                        if (card != null && card.GetHashCode() == hash)
                            return card;
                    }
                }
                catch { /* skip pile */ }
            }
        }
        catch { /* return null */ }

        return null;
    }

    /// <summary>
    /// Resolves a protocol enemy ID (e.g. "nibbit-1") back to a Creature
    /// by parsing the 1-based index from the last dash-separated segment.
    /// </summary>
    private static Creature? ResolveEnemy(string entityId, GameCombatState combatState)
    {
        int lastDash = entityId.LastIndexOf('-');
        if (lastDash < 0)
            return null;
        if (!int.TryParse(entityId.AsSpan(lastDash + 1), out int oneBasedIndex))
            return null;

        int index = oneBasedIndex - 1;

        try
        {
            var enemies = combatState.Enemies;
            if (enemies == null || index < 0 || index >= enemies.Count)
                return null;

            var creature = enemies[index];
            return creature?.IsAlive == true ? creature : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Resolves a protocol potion ID (matching Id.Entry) to a PotionModel
    /// from the player's potion slots.
    /// </summary>
    private static PotionModel? ResolvePotion(string potionId, Player player)
    {
        try
        {
            var slots = player.PotionSlots;
            if (slots == null) return null;

            foreach (var potion in slots)
            {
                try
                {
                    if (potion != null && string.Equals(potion.Id.Entry, potionId, StringComparison.Ordinal))
                        return potion;
                }
                catch { /* skip slot */ }
            }
        }
        catch { /* return null */ }

        return null;
    }

    // ── Game State Accessors ─────────────────────────────────────────

    /// <summary>
    /// Gets the current combat context: Player, PlayerCombatState, and CombatState.
    /// Returns an error string if any required state is unavailable.
    /// </summary>
    private static (Player? player, PlayerCombatState? pcs, GameCombatState? combatState, string? error) GetCombatContext()
    {
        var runManager = RunManager.Instance;
        if (runManager == null || !runManager.IsInProgress)
            return (null, null, null, "No run is currently in progress.");

        IRunState? runState;
        try
        {
            runState = RunManagerStateProp?.GetValue(runManager) as IRunState;
        }
        catch
        {
            runState = null;
        }
        if (runState == null)
            return (null, null, null, "Unable to access run state.");

        Player? player;
        try
        {
            var players = runState.Players;
            if (players == null || players.Count == 0)
                return (null, null, null, "No players found in run state.");
            player = players[0];
        }
        catch (Exception ex)
        {
            return (null, null, null, $"Failed to get player: {ex.Message}");
        }
        if (player == null)
            return (null, null, null, "Player is null.");

        var combatManager = CombatManager.Instance;
        if (combatManager == null || !combatManager.IsInProgress)
            return (null, null, null, "Not currently in combat.");

        GameCombatState? combatState;
        try
        {
            combatState = combatManager.DebugOnlyGetState();
        }
        catch
        {
            combatState = null;
        }
        if (combatState == null)
            return (null, null, null, "Combat state is unavailable.");

        var pcs = player.PlayerCombatState;
        if (pcs == null)
            return (null, null, null, "Player combat state is unavailable.");

        return (player, pcs, combatState, null);
    }

    // ── Argument Helpers ─────────────────────────────────────────────

    /// <summary>
    /// Extracts a string argument from the intent's Arguments dictionary.
    /// Handles JsonElement, string, and other types by calling ToString().
    /// </summary>
    private static string? GetStringArg(GameIntent intent, string key)
    {
        if (intent.Arguments.TryGetValue(key, out var value))
            return value?.ToString();
        return null;
    }

    // ── Result Helpers ───────────────────────────────────────────────

    private static IntentResult Accepted(string? reason = null) => new(
        ProtocolConstants.ProtocolVersion,
        true,
        "accepted",
        reason,
        SnapshotExtractor.CurrentVersion,
        DateTimeOffset.UtcNow);

    private static IntentResult Rejected(string reason) => new(
        ProtocolConstants.ProtocolVersion,
        false,
        "rejected",
        reason,
        SnapshotExtractor.CurrentVersion,
        DateTimeOffset.UtcNow);
}
