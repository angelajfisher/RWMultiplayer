using System;
using HarmonyLib;
using Verse;

namespace GameplayNiceties;

// Keep the original partial fill for line of sight and cover, but treat the occupied cell as a
// solid room boundary when regions are rebuilt. This reads only shared map state on every peer.
internal static class SpikeBarsRoomPatch
{
    private static ThingDef spikeBars;

    internal static void Install()
    {
        spikeBars = DefDatabase<ThingDef>.GetNamedSilentFail("GM_FenceIronStone");
        if (spikeBars == null) return;

        var harmony = new Harmony("angelajfisher.gameplayniceties.spikebarsroom");
        try
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(RegionTypeUtility), nameof(RegionTypeUtility.GetExpectedRegionType)),
                postfix: new HarmonyMethod(typeof(SpikeBarsRoomPatch), nameof(RoomBoundary)));
            spikeBars.description = "A metal fence with stone column segments usually used for gardens or cemeteries. It divides rooms and allows shots and line of sight through, but cannot support a roof.";
            Log.Message("[Gameplay Niceties] Spike bars wall now divides rooms.");
        }
        catch (Exception e)
        {
            harmony.UnpatchAll(harmony.Id);
            Log.Error("[Gameplay Niceties] Spike bars room patch failed and was rolled back: " + e);
        }
    }

    private static void RoomBoundary(IntVec3 c, Map map, ref RegionType __result)
    {
        if (__result != RegionType.None && c.GetEdifice(map)?.def == spikeBars)
            __result = RegionType.None;
    }
}
