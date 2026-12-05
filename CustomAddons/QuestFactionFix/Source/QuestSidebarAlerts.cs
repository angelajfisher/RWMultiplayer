using System.Collections.Generic;
using HarmonyLib;
using Multiplayer.Client;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;
using MP = Multiplayer.Client.Multiplayer;

namespace MultiplayerQuestFactionFix;

public static class QuestSidebarVisibility
{
    // Prefer explicit map ownership for guests and shuttle objects. A quest
    // target without a player-colony owner is ambiguous and remains visible.
    public static Faction TargetOwner(GlobalTargetInfo target)
    {
        var map = target.Map ?? target.Thing?.MapHeld;
        if (QuestOwnership.IsColonyFaction(map?.ParentFaction)) return map.ParentFaction;
        var pawn = target.Thing as Pawn;
        if (QuestOwnership.IsColonyFaction(pawn?.HostFaction)) return pawn.HostFaction;
        if (QuestOwnership.IsColonyFaction(pawn?.Faction)) return pawn.Faction;
        if (target.WorldObject is Caravan caravan && QuestOwnership.IsColonyFaction(caravan.Faction)) return caravan.Faction;
        return null;
    }
    public static bool CanSee(QuestPart part, AlertReport report, Faction viewer)
    {
        if (!QuestOwnership.Enabled || part?.quest == null) return true;
        Faction questOwner = QuestOwnership.Owner(part.quest);
        if (questOwner != null)
            return questOwner == viewer || SharedQuestParticipation.IsParticipant(part.quest, viewer);
        Faction owner = null; bool ambiguous = false;
        foreach (var target in report.AllCulprits)
        {
            var targetOwner = TargetOwner(target);
            if (targetOwner == null) { ambiguous = true; continue; }
            if (owner != null && owner != targetOwner) return true;
            owner = targetOwner;
        }
        return owner == null || ambiguous || owner == viewer;
    }
}

// The cached alert is a presentation-only object, not a game/sync field. Keep
// the object so AlertsReadout removes an already-visible alert on faction switch.
[HarmonyPatch(typeof(QuestPartActivable), nameof(QuestPartActivable.CachedAlert), MethodType.Getter)]
static class QuestPartSidebarAlert
{
    static void Postfix(QuestPartActivable __instance, Alert __result)
    {
        if (!QuestOwnership.Enabled || __result == null) return;
        var report = __instance.AlertReport;
        if (QuestSidebarVisibility.CanSee(__instance, report, MP.RealPlayerFaction)) return;
        if (__result is Alert_Custom custom) custom.report = AlertReport.Inactive;
        else if (__result is Alert_CustomCritical critical) critical.report = AlertReport.Inactive;
    }
}

[HarmonyPatch(typeof(Alert_QuestExpiresSoon), "QuestExpiring", MethodType.Getter)]
static class QuestExpiresForViewer
{
    static bool Prefix(ref Quest __result, ref Quest ___questExpiring)
    {
        if (!QuestOwnership.Enabled) return true;
        int nearest = int.MaxValue;
        ___questExpiring = null;
        var viewer = MP.RealPlayerFaction;
        foreach (var quest in Find.QuestManager.questsInDisplayOrder)
        {
            if (quest.dismissed || quest.Historical || quest.initiallyAccepted || quest.State != QuestState.NotYetAccepted ||
                quest.TicksUntilExpiry <= 0 || quest.TicksUntilExpiry >= 60000 || quest.TicksUntilExpiry >= nearest ||
                !QuestOwnership.ShouldShow(quest, viewer)) continue;
            ___questExpiring = quest; nearest = quest.TicksUntilExpiry;
        }
        __result = ___questExpiring;
        return false;
    }
}

// The vanilla alert stops at the first ritual on any loaded map. Filter while
// scanning, rather than hiding that result, so a second local ritual is found.
[HarmonyPatch(typeof(Alert_CultistPsychicRitual), nameof(Alert_CultistPsychicRitual.GetReport))]
static class CultistRitualForViewer
{
    private static bool Prefix(ref AlertReport __result, ref Lord ___ritualLord,
        ref PsychicRitualToil_InvokeHorax ___invokeToil, ref GlobalTargetInfo ___invoker)
    {
        if (!QuestOwnership.Enabled) return true;
        var viewer = MP.RealPlayerFaction;
        foreach (var map in Find.Maps)
        {
            var owner = map.ParentFaction;
            if (QuestOwnership.IsColonyFaction(owner) && owner != viewer) continue;
            foreach (var lord in map.lordManager.lords)
            {
                if (lord.faction != Faction.OfHoraxCult || lord.CurLordToil is not LordToil_PsychicRitual ritual ||
                    ritual.RitualData.done || ritual.RitualData.CurPsychicRitualToil is not PsychicRitualToil_InvokeHorax { invokerRole: not null } invoke)
                    continue;
                var pawn = ritual.RitualData.psychicRitual.assignments?.FirstAssignedPawn(invoke.invokerRole);
                if (pawn == null) continue;
                ___ritualLord = lord; ___invokeToil = invoke; ___invoker = pawn;
                __result = AlertReport.CulpritIs(___invoker);
                return false;
            }
        }
        ___ritualLord = null; ___invokeToil = null; ___invoker = default;
        __result = false;
        return false;
    }
}

// The vanilla alert stops at the first reimplant-xenogerm lord on any loaded map,
// regardless of faction. Filter while scanning, rather than hiding that result, so
// a second local case is still found.
[HarmonyPatch(typeof(Alert_ReimplantationAvailable), nameof(Alert_ReimplantationAvailable.GetReport))]
static class ReimplantationForViewer
{
    private static bool Prefix(ref AlertReport __result, ref Pawn ___waitingPawn)
    {
        if (!QuestOwnership.Enabled) return true;
        var viewer = MP.RealPlayerFaction;
        foreach (var map in Find.Maps)
        {
            var owner = map.ParentFaction;
            if (QuestOwnership.IsColonyFaction(owner) && owner != viewer) continue;
            foreach (var lord in map.lordManager.lords)
            {
                if (lord.CurLordToil is not LordToil_ReimplantXenogerm toil) continue;
                ___waitingPawn = toil.Data.target;
                __result = AlertReport.CulpritIs(___waitingPawn);
                return false;
            }
        }
        ___waitingPawn = null;
        __result = false;
        return false;
    }
}
