using System;
using HarmonyLib;
using RimWorld;
using Verse;

namespace GameplayNiceties;

// Large doors require full-cover walls by default. The ReBuild room boundary keeps these bars
// partial-cover, so accept them explicitly without changing their shooting or roof behavior.
internal static class SpikeBarsDoorSupport
{
    private static ThingDef spikeBars;

    internal static void Install()
    {
        if (!ModsConfig.IsActive("ReBuild.COTR.DoorsAndCorners")) return;
        spikeBars = DefDatabase<ThingDef>.GetNamedSilentFail("GM_FenceIronStone");
        if (spikeBars == null) return;

        var harmony = new Harmony("angelajfisher.gameplayniceties.spikebarsdoorsupport");
        try
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(DoorUtility), nameof(DoorUtility.EncapsulatingWallAt)),
                postfix: new HarmonyMethod(typeof(SpikeBarsDoorSupport), nameof(AcceptSpikeBars)));
        }
        catch (Exception e)
        {
            harmony.UnpatchAll(harmony.Id);
            Log.Error("[Gameplay Niceties] Spike bars door support patch failed: " + e);
        }
    }

    private static void AcceptSpikeBars(IntVec3 cell, Map map, bool includeUnbuilt, ref bool __result)
    {
        if (__result || !cell.InBounds(map)) return;
        if (cell.GetEdifice(map)?.def == spikeBars)
        {
            __result = true;
            return;
        }
        if (!includeUnbuilt) return;
        foreach (Thing thing in cell.GetThingList(map))
        {
            if ((thing is Blueprint blueprint && blueprint.def.entityDefToBuild == spikeBars) ||
                (thing is Frame frame && frame.BuildDef == spikeBars))
            {
                __result = true;
                return;
            }
        }
    }
}
