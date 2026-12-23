using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MultifactionCompat;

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
    public static void Remember(Quest quest)
    {
        if (!QuestOwnership.Enabled || quest == null) return;
        var owner = QuestOwnership.Owner(quest);
        records.GetOrCreateValue(quest).factionId = QuestOwnership.IsColonyFaction(owner) ? owner.loadID : -1;
    }

    // For a mod whose quests name no colony map or target of their own (so ownership can't be
    // inferred) to assign the colony that generated the quest. Only fills a missing owner, so a
    // quest that resolves normally is never overridden; later cleanup finds it through Owner().
    // Call it when the quest is created, while the generating colony's faction context is active.
    public static void Claim(Quest quest, Faction faction)
    {
        if (!QuestOwnership.Enabled || quest == null || !QuestOwnership.IsColonyFaction(faction)) return;
        if (QuestOwnership.IsColonyFaction(QuestOwnership.Owner(quest))) return;
        records.GetOrCreateValue(quest).factionId = faction.loadID;
    }
    // General fallback: a quest that names no colony (a pawn-only or follow-up quest, a decree,
    // a dropped-off reward) belongs to the colony whose context generated it. Only applies while a
    // map is being ticked or a command executed (so a colony's storyteller or action is acting),
    // never in the world context, and never for quests that are public by nature.
    public static void ClaimFromGeneratingContext(Quest quest)
    {
        if (!QuestOwnership.Enabled || quest == null) return;
        if (Multiplayer.Client.Multiplayer.MapContext == null) return;
        var faction = Faction.OfPlayer;
        if (!QuestOwnership.IsColonyFaction(faction)) return;
        if (QuestOwnership.IsColonyFaction(QuestOwnership.Owner(quest))) return;
        if (QuestOwnership.IsPublicByNature(quest))
        {
            Log.Message($"[Multifaction Compat] Quest {quest.root?.defName} stays public (world tile, trade request or endgame).");
            return;
        }
        Claim(quest, faction);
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
    private static void Prefix(Quest quest)
    {
        QuestOwnerMemory.Remember(quest);
        QuestOwnerMemory.ClaimFromGeneratingContext(quest);
    }
}

[HarmonyPatch(typeof(Quest), nameof(Quest.ExposeData))]
internal static class SaveQuestOwner
{
    private static void Postfix(Quest __instance) => QuestOwnerMemory.Expose(__instance);
}
