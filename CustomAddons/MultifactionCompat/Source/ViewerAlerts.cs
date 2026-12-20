using HarmonyLib;
using Multiplayer.Client;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;
using MP = Multiplayer.Client.Multiplayer;

namespace MultifactionCompat;

// Vanilla DLC alerts that scan every map regardless of which player faction owns it. These are not
// quest alerts; they live in this addon (not core) because they reuse QuestOwnership's colony checks.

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
