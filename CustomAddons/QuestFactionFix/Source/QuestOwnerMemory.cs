using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MultiplayerQuestFactionFix;

// Quest cleanup can remove the very map/pawn references used to infer ownership.
// Only simulation lifecycle hooks record it; UI queries never write this state.
public static class QuestOwnerMemory
{
    private sealed class Record { public Record() { } internal int factionId = -1; }
    private static readonly ConditionalWeakTable<Quest, Record> records = new();
    public static Faction Owner(Quest quest)
    {
        if (quest == null || !records.TryGetValue(quest, out var record) || record.factionId < 0) return null;
        foreach (var faction in Find.FactionManager.AllFactionsListForReading)
            if (faction.loadID == record.factionId) return faction;
        return null;
    }
    // Quests with no colony map or look target of their own: the colony whose
    // context generated them owns them (their only world object is a foreign settlement).
    private static bool OwnedByGeneratingColony(Quest quest) =>
        quest.root?.defName?.StartsWith("RotR_Quest_", StringComparison.Ordinal) == true;

    public static void Remember(Quest quest, bool creation = false)
    {
        if (!QuestOwnership.Enabled || quest == null) return;
        var owner = QuestOwnership.Owner(quest);
        // Only at creation: the active faction context is meaningful there, not at
        // End/Cleanup. Later calls find this record through Owner(quest).
        if (creation && !QuestOwnership.IsColonyFaction(owner) && OwnedByGeneratingColony(quest))
            owner = Faction.OfPlayer;
        records.GetOrCreateValue(quest).factionId = QuestOwnership.IsColonyFaction(owner) ? owner.loadID : -1;
    }
    public static void Expose(Quest quest)
    {
        var record = records.GetOrCreateValue(quest);
        Scribe_Values.Look(ref record.factionId, "questFactionFixOwner", -1);
    }
}

[HarmonyPatch]
internal static class RememberQuestOwnerBeforeCleanup
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(Quest), nameof(Quest.End));
        yield return AccessTools.Method(typeof(Quest), nameof(Quest.CleanupQuestParts));
    }
    [HarmonyPriority(Priority.First + 200)]
    private static void Prefix(Quest __instance) => QuestOwnerMemory.Remember(__instance);
}

[HarmonyPatch(typeof(QuestManager), nameof(QuestManager.Add))]
internal static class RememberNewQuestOwner
{
    private static void Prefix(Quest quest) => QuestOwnerMemory.Remember(quest, creation: true);
}

[HarmonyPatch(typeof(Quest), nameof(Quest.ExposeData))]
internal static class SaveQuestOwner
{
    private static void Postfix(Quest __instance) => QuestOwnerMemory.Expose(__instance);
}
