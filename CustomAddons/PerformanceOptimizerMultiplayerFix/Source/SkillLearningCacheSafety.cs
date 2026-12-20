using System;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace PerformanceOptimizerMultiplayerFix;

// PO keys this cache by Pawn, although the answer depends on the skill and direct argument.
internal static class SkillLearningCacheSafety
{
    private const string Owner = "angelajfisher.performanceoptimizer.skill-learning";
    private static bool installed;

    internal static void Register()
    {
        var h = new Harmony(Owner + ".init");
        var hook = new HarmonyMethod(typeof(SkillLearningCacheSafety), nameof(Install)) { priority = Priority.First };
        h.Patch(AccessTools.Method(typeof(Game), nameof(Game.LoadGame)), prefix: hook);
        h.Patch(AccessTools.Method(typeof(Game), nameof(Game.InitNewGame)), prefix: hook);
    }

    internal static void Install()
    {
        if (installed) return;
        var type = AccessTools.TypeByName("PerformanceOptimizer.Optimization_SkillRecord_LearnRateFactor");
        if (type == null) return; // Optional optimizer or an upstream replacement.
        var h = new Harmony(Owner);
        try
        {
            var prefix = AccessTools.DeclaredMethod(type, "Prefix");
            var postfix = AccessTools.DeclaredMethod(type, "Postfix");
            var target = AccessTools.DeclaredMethod(typeof(SkillRecord), nameof(SkillRecord.LearnRateFactor), new[] { typeof(bool) });
            if (prefix == null || postfix == null || target == null || !prefix.IsStatic || !postfix.IsStatic ||
                prefix.ReturnType != typeof(bool) || postfix.ReturnType != typeof(void))
                throw new MissingMethodException("Performance Optimizer skill-learning cache hooks changed");
            var p = prefix.GetParameters(); var q = postfix.GetParameters();
            if (p.Length != 3 || q.Length != 3 || p[0].ParameterType != typeof(Pawn) || q[0].ParameterType != typeof(Pawn) ||
                !p[1].IsOut || !p[1].ParameterType.IsByRef || p[1].ParameterType.GetElementType() != q[1].ParameterType ||
                p[2].ParameterType != typeof(float).MakeByRefType() || q[2].ParameterType != typeof(float).MakeByRefType())
                throw new InvalidOperationException("Unsupported Performance Optimizer skill-learning cache signature");
            h.Patch(prefix, prefix: new HarmonyMethod(typeof(SkillLearningCacheSafety), nameof(BypassPrefix)) { priority = Priority.First });
            h.Patch(postfix, prefix: new HarmonyMethod(typeof(SkillLearningCacheSafety), nameof(BypassPostfix)) { priority = Priority.First });
            // Rebuild the caller after hooking PO, so earlier inlined hooks cannot remain active.
            h.Patch(target, postfix: new HarmonyMethod(typeof(SkillLearningCacheSafety), nameof(RebuildMarker)) { priority = Priority.Last });
            installed = true;
            Log.Message("[PO Multiplayer Compatibility] Multiplayer skill learning bypasses Performance Optimizer's per-pawn learning-rate cache.");
        }
        catch (Exception e)
        {
            h.UnpatchAll(Owner);
            Log.Error("[PO Multiplayer Compatibility] Skill learning cache guard failed; rolled back: " + e);
        }
    }

    internal static bool BypassPrefix(ref bool __result)
    {
        if (!MP.IsInMultiplayer) return true;
        __result = true; // The optimizer prefix reports that the real calculation should run.
        return false;
    }
    internal static bool BypassPostfix() => !MP.IsInMultiplayer;
    internal static void RebuildMarker() { }
}
