using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

// Multifaction: doors on another player faction's map are forbidden for visiting colonists because
// forbid state is per faction. See DoorVisitorRule. Dubs Bad Hygiene fixtures get the same treatment in
// MultifactionCompat's DubsHygieneVisitorFixturePatch.
[HarmonyPatch(typeof(ForbidUtility), nameof(ForbidUtility.IsForbidden), typeof(Thing), typeof(Faction))]
static class DoorVisitorForbiddenPatch
{
    [HarmonyPriority(Priority.Last)]
    static void Postfix(Thing t, Faction faction, ref bool __result)
    {
        if (!__result || Multiplayer.Client == null || faction == null || t is not Building_Door) return;
        var owner = t.Faction;
        if (owner == null) return;
        if (!DoorVisitorRule.FollowsOwner(true, faction.IsPlayer, owner.IsPlayer, owner == faction, faction.HostileTo(owner))) return;
        __result = ForbidUtility.IsForbidden(t, owner); // owner != faction, so this cannot recurse
    }
}
