using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

// Multifaction: a colonist of one player faction on another's map cannot find recreation buildings,
// joy items or books, because FactionUtility.IsPoliticallyProper requires thing.Faction == pawn.Faction.
// Callers: JoyGiver_InteractBuilding, JoyGiver_Ingest, BookUtility. See PoliticalProprietyRule.
[HarmonyPatch(typeof(FactionUtility), nameof(FactionUtility.IsPoliticallyProper))]
static class PoliticalProprietyPatch
{
    static void Postfix(Thing thing, Pawn pawn, ref bool __result)
    {
        if (__result) return;
        __result = PoliticalProprietyRule.Proper(false,
            thing.Faction is { IsPlayer: true }, pawn.Faction is { IsPlayer: true });
    }
}
