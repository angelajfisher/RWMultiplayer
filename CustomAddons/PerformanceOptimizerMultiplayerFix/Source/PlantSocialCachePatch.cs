using System;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace PerformanceOptimizerMultiplayerFix
{
    internal static class PlantSocialCachePatch
    {
        internal static void InstallPlants(Harmony h)
        {
            var t = AccessTools.TypeByName("PerformanceOptimizer.Optimization_Plant_TickLong");
            if (t == null) return;
            var prefix = AccessTools.DeclaredMethod(t, "Prefix", new[] { typeof(Plant) });
            var rateInt = AccessTools.DeclaredMethod(t, "ThrottleRateInt", new[] { typeof(Plant) });
            var rateFloat = AccessTools.DeclaredMethod(t, "ThrottleRateFloat", new[] { typeof(Plant) });
            if (prefix == null || prefix.ReturnType != typeof(bool) || rateInt == null || rateInt.ReturnType != typeof(int) || rateFloat == null || rateFloat.ReturnType != typeof(float))
                throw new InvalidOperationException("Unsupported Performance Optimizer plant throttle hooks.");
            h.Patch(prefix, prefix: new HarmonyMethod(typeof(PlantSocialCachePatch), nameof(AllowOriginal)) { priority = Priority.First });
            // PO's transpiler replaces vanilla 2000-tick increments with these helpers.
            // Bypassing only its Prefix would age plants at the throttled rate every tick.
            h.Patch(rateInt, prefix: new HarmonyMethod(typeof(PlantSocialCachePatch), nameof(PlantRateInt)) { priority = Priority.First });
            h.Patch(rateFloat, prefix: new HarmonyMethod(typeof(PlantSocialCachePatch), nameof(PlantRateFloat)) { priority = Priority.First });
            // Rebuild the live caller so previously inlined PO helpers cannot survive.
            h.Patch(AccessTools.Method(typeof(Plant), "TickLong"), postfix: new HarmonyMethod(typeof(PlantSocialCachePatch), nameof(PipelineMarker)));
            Log.Message("[PO Multiplayer Compatibility] Multiplayer plants use every vanilla long tick and 2000-tick increments; PO plant throttling retained in single-player.");
        }
        internal static void InstallSocial(Harmony h)
        {
            var t = AccessTools.TypeByName("PerformanceOptimizer.Optimization_Pawn_InteractionsTracker_CurrentSocialMode");
            if (t == null) return;
            var prefix = AccessTools.DeclaredMethod(t, "Prefix");
            var postfix = AccessTools.DeclaredMethod(t, "Postfix");
            if (prefix == null || postfix == null || prefix.ReturnType != typeof(bool) || postfix.ReturnType != typeof(void))
                throw new InvalidOperationException("Unsupported Performance Optimizer social-mode hooks.");
            var p=prefix.GetParameters(); var q=postfix.GetParameters();
            if(p.Length!=3 || q.Length!=2 || p[0].ParameterType!=typeof(Pawn) || !p[1].IsOut ||
                p[1].ParameterType.GetElementType()!=q[0].ParameterType || p[2].ParameterType!=typeof(RandomSocialMode).MakeByRefType() || q[1].ParameterType!=p[2].ParameterType)
                throw new InvalidOperationException("Unsupported Performance Optimizer social-mode signature.");
            h.Patch(prefix, prefix: new HarmonyMethod(typeof(PlantSocialCachePatch), nameof(AllowOriginal)) { priority = Priority.First });
            h.Patch(postfix, prefix: new HarmonyMethod(typeof(PlantSocialCachePatch), nameof(SkipCacheWrite)) { priority = Priority.First });
            h.Patch(AccessTools.PropertyGetter(typeof(Pawn_InteractionsTracker), "CurrentSocialMode"), postfix: new HarmonyMethod(typeof(PlantSocialCachePatch), nameof(PipelineMarker)));
            Log.Message("[PO Multiplayer Compatibility] Multiplayer social mode calculated fresh; PO social-mode caching retained in single-player.");
        }
        internal static bool AllowOriginal(ref bool __result)
        { if(!MP.IsInMultiplayer) return true; __result=true; return false; }
        internal static bool SkipCacheWrite() => !MP.IsInMultiplayer;
        internal static bool PlantRateInt(ref int __result)
        { if(!MP.IsInMultiplayer) return true; __result=2000; return false; }
        internal static bool PlantRateFloat(ref float __result)
        { if(!MP.IsInMultiplayer) return true; __result=2000f; return false; }
        internal static void PipelineMarker() { }
    }
}
