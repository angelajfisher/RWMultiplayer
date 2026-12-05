using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Multiplayer.Client;
using RimWorld;
using Verse;
using MP = Multiplayer.Client.Multiplayer;

namespace MultiplayerQuestFactionFix;

// The archonexus quest is shared and has only one wealth signal. Evaluate the
// signal for any eligible colony, then direct its letter only to eligible ones.
internal static class ArchonexusWealth
{
    internal static bool Applies(Quest quest) => QuestOwnership.Enabled &&
        quest?.root?.defName?.StartsWith("EndGame_ArchonexusVictory_", StringComparison.Ordinal) == true;

    internal static float ForFaction(Faction faction)
    {
        if (!QuestOwnership.IsColonyFaction(faction)) return 0f;
        float total = 0f;
        using (QuestFactionScope.Enter(faction, null))
            foreach (var map in Find.Maps)
                if (map.ParentFaction == faction && map.IsPlayerHome)
                    total += map.wealthWatcher.WealthTotal;
        return total;
    }

    internal static IEnumerable<Faction> Colonies() => Find.FactionManager.AllFactionsListForReading
        .Where(QuestOwnership.IsColonyFaction).OrderBy(f => f.loadID);

    internal static IEnumerable<Faction> Eligible(Quest quest, float required)
    {
        var owner = QuestOwnership.Owner(quest);
        return Colonies().Where(f => (owner == null || owner == f) && ForFaction(f) >= required);
    }

    internal static bool IsWealthReminder(Letter letter)
    {
        var quest = ActionableLetters.QuestFor(letter);
        if (!Applies(quest) || letter is not StandardLetter) return false;
        return string.Equals(letter.Label.ToString(),
            ((string)"LetterLabelArchonexusWealthReached".Translate(quest.name)), StringComparison.Ordinal);
    }

    internal static List<Faction> ReminderRecipients(Letter letter)
    {
        var quest = ActionableLetters.QuestFor(letter);
        var requirement = quest.parts.OfType<QuestPart_RequirementsToAcceptPlayerWealth>().FirstOrDefault();
        return requirement == null ? new List<Faction>() : Eligible(quest, requirement.requiredPlayerWealth).ToList();
    }
}

[HarmonyPatch(typeof(QuestPart_PlayerWealth), nameof(QuestPart_PlayerWealth.QuestPartTick))]
internal static class ArchonexusWealthTick
{
    private static bool Prefix(QuestPart_PlayerWealth __instance)
    {
        if (!ArchonexusWealth.Applies(__instance.quest)) return true;
        if (Find.TickManager.TicksGame % 60 == 0 && ArchonexusWealth.Eligible(__instance.quest, __instance.playerWealth).Any())
            __instance.Complete();
        return false;
    }
}

[HarmonyPatch(typeof(QuestPart_Filter_PlayerWealth), "Pass")]
internal static class ArchonexusWealthFilter
{
    private static bool Prefix(QuestPart_Filter_PlayerWealth __instance, ref bool __result)
    {
        if (!ArchonexusWealth.Applies(__instance.quest)) return true;
        __result = ArchonexusWealth.Eligible(__instance.quest, __instance.minPlayerWealth).Any();
        return false;
    }
}

[HarmonyPatch(typeof(QuestPart_RequirementsToAcceptPlayerWealth), nameof(QuestPart_RequirementsToAcceptPlayerWealth.CanAccept))]
internal static class ArchonexusWealthAcceptance
{
    private static bool Prefix(QuestPart_RequirementsToAcceptPlayerWealth __instance, ref AcceptanceReport __result)
    {
        if (!ArchonexusWealth.Applies(__instance.quest)) return true;
        // UI is local; synchronized commands use the command's faction context.
        var faction = MP.Ticking || MP.ExecutingCmds ? Faction.OfPlayer : MP.RealPlayerFaction;
        bool qualifies = QuestOwnership.IsColonyFaction(faction)
            ? ArchonexusWealth.ForFaction(faction) >= __instance.requiredPlayerWealth
            : (MP.Ticking || MP.ExecutingCmds) && ArchonexusWealth.Eligible(__instance.quest, __instance.requiredPlayerWealth).Any();
        __result = qualifies ? true : new AcceptanceReport("QuestRequiredPlayerWealth".Translate(__instance.requiredPlayerWealth.ToStringMoney()));
        return false;
    }
}
