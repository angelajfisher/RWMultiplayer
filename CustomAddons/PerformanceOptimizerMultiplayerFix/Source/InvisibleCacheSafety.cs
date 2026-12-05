using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace PerformanceOptimizerMultiplayerFix;

// RimWorld 1.7 pathfinding jobs invoke this utility from multiple threads.
// The old optimizer's Dictionary and cached values are not thread-safe.
internal static class InvisibleCacheSafety
{
    internal static void Register()
    {
#if RW17
        var harmony = new Harmony("angelajfisher.performanceoptimizer.thread-safety-init");
        var prefix = new HarmonyMethod(typeof(InvisibleCacheSafety), nameof(Install));
        harmony.Patch(AccessTools.Method(typeof(Game), nameof(Game.LoadGame)), prefix: prefix);
        harmony.Patch(AccessTools.Method(typeof(Game), nameof(Game.InitNewGame)), prefix: prefix);
#endif
    }

    internal static void Install()
    {
#if RW17
        try
        {
            var optimizer = AccessTools.TypeByName("PerformanceOptimizer.Optimization_PawnUtility_IsInvisible");
            if (optimizer == null) return;
            var cache = AccessTools.Field(optimizer, "cachedResults");
            // Do not interfere with an upstream replacement using a different cache implementation.
            if (cache == null || !cache.FieldType.IsGenericType || cache.FieldType.GetGenericTypeDefinition() != typeof(Dictionary<,>)) return;
            var target = AccessTools.Method(typeof(InvisibilityUtility), nameof(InvisibilityUtility.IsPsychologicallyInvisible));
            var prefix = AccessTools.DeclaredMethod(optimizer, "Prefix");
            var postfix = AccessTools.DeclaredMethod(optimizer, "Postfix");
            if (target == null || prefix == null || postfix == null)
                throw new MissingMethodException("Performance Optimizer invisibility patch changed");
            var info = Harmony.GetPatchInfo(target);
            if (info == null) return;
            bool installedPrefix = info.Prefixes.Any(p => p.PatchMethod == prefix);
            bool installedPostfix = info.Postfixes.Any(p => p.PatchMethod == postfix);
            if (!installedPrefix && !installedPostfix) return;
            var harmony = new Harmony("angelajfisher.performanceoptimizer.thread-safety");
            if (installedPrefix) harmony.Unpatch(target, prefix);
            if (installedPostfix) harmony.Unpatch(target, postfix);
            var remaining = Harmony.GetPatchInfo(target);
            if (remaining != null && (remaining.Prefixes.Any(p => p.PatchMethod == prefix) || remaining.Postfixes.Any(p => p.PatchMethod == postfix)))
                throw new InvalidOperationException("Optimizer invisibility hooks remain installed");
            Log.Message("[PO Multiplayer Compatibility] Disabled the non-thread-safe invisibility cache on RimWorld 1.7; other optimizer caches remain active.");
        }
        catch (Exception e)
        {
            Log.Error("[PO Multiplayer Compatibility] Could not disable the unsafe invisibility cache: " + e);
        }
#endif
    }
}
