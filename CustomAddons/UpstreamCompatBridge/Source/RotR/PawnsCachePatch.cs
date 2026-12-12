using System;
using HarmonyLib;
using Multiplayer.API;
using Verse;

namespace UpstreamCompatBridge.RotR
{
    // Romance on the Rim memoizes lover opinions for 3000 ticks (PawnsCache) inside the
    // MissingLover and WorryAboutLoversHealth thought workers. Those workers also run from
    // local UI (mood tab, tooltips), so a cache entry can be created or refreshed on one peer
    // at a different tick than the other, and the simulation then reads different opinions.
    // In multiplayer the getter is evaluated on every call instead; single-player is unchanged.
    internal static class PawnsCachePatch
    {
        internal static void Install(Harmony harmony)
        {
            var open = AccessTools.TypeByName("RomanceOnTheRim.PawnsCache`2");
            if (open == null) return;
            var closed = open.MakeGenericType(typeof(int), typeof(int));
            var tryGet = AccessTools.DeclaredMethod(closed, "TryGet",
                new[] { typeof(int), typeof(Pawn), typeof(Pawn), typeof(Func<Pawn, Pawn, int>) });
            if (tryGet == null || tryGet.ReturnType != typeof(int))
                throw new InvalidOperationException("Unsupported Romance on the Rim PawnsCache signature.");
            harmony.Patch(tryGet, prefix: new HarmonyMethod(typeof(PawnsCachePatch), nameof(Prefix)) { priority = Priority.First });
            Log.Message("[Upstream Compat Bridge] Romance on the Rim lover-opinion cache bypassed in multiplayer.");
        }

        internal static bool Prefix(Pawn pawn, Pawn lover, Func<Pawn, Pawn, int> getter, ref int __result)
        {
            if (!MP.IsInMultiplayer) return true;
            __result = getter(pawn, lover);
            return false;
        }
    }
}
