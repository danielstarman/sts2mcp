using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace Sts2McpBridge.Patches;

/// <summary>
/// Harmony patches on non-async Godot Node and game manager methods.
/// These fire as real-time streaming events — no polling.
/// Pattern matches quickRestart's NPauseMenu._Ready patch.
/// </summary>

// ── Room entry (Godot _Ready lifecycle) ──────────────────────────

[HarmonyPatch(typeof(NCombatRoom), "_Ready")]
internal static class PatchCombatRoomReady
{
    [HarmonyPostfix]
    static void Postfix() => BridgeLifecycle.Instance.RequestSnapshot();
}

[HarmonyPatch(typeof(NMapRoom), "_Ready")]
internal static class PatchMapRoomReady
{
    [HarmonyPostfix]
    static void Postfix() => BridgeLifecycle.Instance.RequestSnapshot();
}

[HarmonyPatch(typeof(NEventRoom), "_Ready")]
internal static class PatchEventRoomReady
{
    [HarmonyPostfix]
    static void Postfix() => BridgeLifecycle.Instance.RequestSnapshot();
}

[HarmonyPatch(typeof(NRestSiteRoom), "_Ready")]
internal static class PatchRestSiteRoomReady
{
    [HarmonyPostfix]
    static void Postfix() => BridgeLifecycle.Instance.RequestSnapshot();
}

// ── Combat lifecycle ─────────────────────────────────────────────

[HarmonyPatch(typeof(CombatManager), nameof(CombatManager.SetUpCombat))]
internal static class PatchSetUpCombat
{
    [HarmonyPostfix]
    static void Postfix() => BridgeLifecycle.Instance.RequestSnapshot();
}

[HarmonyPatch(typeof(CombatManager), nameof(CombatManager.Reset))]
internal static class PatchCombatReset
{
    [HarmonyPostfix]
    static void Postfix() => BridgeLifecycle.Instance.RequestSnapshot();
}

// ── Turn management ──────────────────────────────────────────────

[HarmonyPatch(typeof(PlayerCombatState), nameof(PlayerCombatState.ResetEnergy))]
internal static class PatchResetEnergy
{
    [HarmonyPostfix]
    static void Postfix() => BridgeLifecycle.Instance.RequestSnapshot();
}

// ── Card movement ────────────────────────────────────────────────

[HarmonyPatch(typeof(CardPile), nameof(CardPile.AddInternal))]
internal static class PatchCardAdded
{
    [HarmonyPostfix]
    static void Postfix() => BridgeLifecycle.Instance.RequestSnapshot();
}

[HarmonyPatch(typeof(CardPile), nameof(CardPile.RemoveInternal))]
internal static class PatchCardRemoved
{
    [HarmonyPostfix]
    static void Postfix() => BridgeLifecycle.Instance.RequestSnapshot();
}
