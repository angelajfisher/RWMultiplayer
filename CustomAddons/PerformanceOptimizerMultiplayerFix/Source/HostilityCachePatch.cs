using System;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace PerformanceOptimizerMultiplayerFix
{
    internal static class HostilityCachePatch
    {
        internal static void Install(Harmony harmony)
        {
            var type = AccessTools.TypeByName("PerformanceOptimizer.Optimization_JobGiver_ConfigurableHostilityResponse");
            if (type == null) return;
            var prefix = AccessTools.DeclaredMethod(type, "Prefix");
            var target = AccessTools.DeclaredMethod(typeof(JobGiver_ConfigurableHostilityResponse), "TryGiveJob", new[] { typeof(Pawn) });
            if (prefix == null || target == null || prefix.ReturnType != typeof(bool))
                throw new InvalidOperationException("Unsupported Performance Optimizer hostility-response hook.");
            var args = prefix.GetParameters();
            if (args.Length != 1 || args[0].ParameterType != typeof(Pawn))
                throw new InvalidOperationException("Unsupported Performance Optimizer hostility-response signature.");
            harmony.Patch(prefix, prefix: new HarmonyMethod(typeof(HostilityCachePatch), nameof(BeforePrefix)) { priority = Priority.First });
            // Rebuild the original wrapper after patching the tiny PO hook: Mono
            // can inline it in a wrapper assembled before this mod initializes.
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(HostilityCachePatch), nameof(PipelineMarker)));
            Log.Message("[PO Multiplayer Compatibility] Multiplayer hostility response no longer uses Performance Optimizer's unsaved per-pawn throttle.");
        }

        internal static bool BeforePrefix(ref bool __result)
        {
            if (!MP.IsInMultiplayer) return true;
            __result = true;
            return false;
        }

        internal static void PipelineMarker() { }
    }
}
