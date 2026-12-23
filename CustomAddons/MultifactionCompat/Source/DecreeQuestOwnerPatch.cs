using System;
using HarmonyLib;
using RimWorld;
using RimWorld.QuestGen;

namespace MultifactionCompat;

// Royalty decrees (including the "wild decree" mental break) generate a quest whose only
// anchor is the asker pawn, so no part names a colony map and ownership cannot be inferred:
// the quest (quest tab) and the letter IssueDecree sends right after were public to every colony.
// Claim the quest for the asker's colony while it is created, before the letter is routed.
// Scoped to IssueDecree so other asker-based quests (trader or ally quests) keep resolving normally.
[HarmonyPatch(typeof(Pawn_RoyaltyTracker), nameof(Pawn_RoyaltyTracker.IssueDecree))]
internal static class DecreeQuestOwnerPatch
{
    [ThreadStatic] internal static Faction askerFaction;

    private static void Prefix(Pawn_RoyaltyTracker __instance, ref Faction __state)
    {
        __state = askerFaction;
        var faction = __instance?.pawn?.Faction;
        askerFaction = QuestOwnership.Enabled && QuestOwnership.IsColonyFaction(faction) ? faction : null;
    }

    private static void Finalizer(Faction __state) => askerFaction = __state;
}

[HarmonyPatch(typeof(QuestUtility), nameof(QuestUtility.GenerateQuestAndMakeAvailable),
    new[] { typeof(QuestScriptDef), typeof(Slate) })]
internal static class DecreeQuestClaimPatch
{
    private static void Postfix(Quest __result)
    {
        var faction = DecreeQuestOwnerPatch.askerFaction;
        if (faction != null && __result != null) QuestOwnerMemory.Claim(__result, faction);
    }
}
