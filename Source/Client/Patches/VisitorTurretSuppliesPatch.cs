using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

// Multifaction: a colonist of one player faction sent to man another player faction's mortar has to fetch
// shells (and mortar barrels) from that faction's map, but items are only "allowed" for the faction that
// spawned them, so JobDriver_ManTurret finds "no unreserved shells" and gives up before manning the turret.
// While a pawn is on the ManTurret job for a turret owned by a different, non-hostile player faction, an
// item (not a pawn or building) follows the turret owner's allow/forbid setting instead. Nothing else a
// visitor does is affected, and the owner can still forbid the shells.
[HarmonyPatch(typeof(ForbidUtility), nameof(ForbidUtility.IsForbidden), typeof(Thing), typeof(Pawn))]
static class VisitorTurretSuppliesPatch
{
    [HarmonyPriority(Priority.Last)]
    static void Postfix(Thing t, Pawn pawn, ref bool __result)
    {
        if (!__result || Multiplayer.Client == null || t is Pawn or Building) return;
        if (pawn?.Faction is not { IsPlayer: true } visitor) return;
        var job = pawn.CurJob;
        if (job == null || job.def != JobDefOf.ManTurret) return;
        if (job.targetA.Thing is not Building_TurretGun { Faction: { IsPlayer: true } owner }) return;
        if (owner == visitor || visitor.HostileTo(owner)) return;
        __result = ForbidUtility.IsForbidden(t, owner); // owner != visitor, so the faction overload cannot recurse here
    }
}
