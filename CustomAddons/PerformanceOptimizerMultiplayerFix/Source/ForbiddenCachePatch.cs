using System;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace PerformanceOptimizerMultiplayerFix;

// A cached forbidden result can outlive an explicit Forbid/Allow command.
internal static class ForbiddenCachePatch
{
    internal static void Install(Harmony h)
    {
        var optimizer = AccessTools.TypeByName("PerformanceOptimizer.Optimization_ForbidUtility_IsForbidden");
        if (optimizer == null) return;
        var prefix = AccessTools.DeclaredMethod(optimizer, "Prefix");
        var postfix = AccessTools.DeclaredMethod(optimizer, "Postfix");
        var target = AccessTools.DeclaredMethod(typeof(ForbidUtility), nameof(ForbidUtility.IsForbidden), new[] { typeof(Thing), typeof(Pawn) });
        if (prefix == null || postfix == null || target == null || !prefix.IsStatic || !postfix.IsStatic ||
            prefix.ReturnType != typeof(bool) || postfix.ReturnType != typeof(void))
            throw new MissingMethodException("Performance Optimizer forbidden cache hooks changed");
        var p = prefix.GetParameters(); var q = postfix.GetParameters();
        if (p.Length != 4 || q.Length != 2 || p[0].ParameterType != typeof(Thing) || p[1].ParameterType != typeof(Pawn) ||
            !p[2].IsOut || !p[2].ParameterType.IsByRef || p[2].ParameterType.GetElementType() != q[0].ParameterType ||
            p[3].ParameterType != typeof(bool).MakeByRefType() || q[1].ParameterType != typeof(bool).MakeByRefType())
            throw new InvalidOperationException("Unsupported Performance Optimizer forbidden cache signature");
        h.Patch(prefix, prefix: new HarmonyMethod(typeof(ForbiddenCachePatch), nameof(BypassPrefix)) { priority = Priority.First });
        h.Patch(postfix, prefix: new HarmonyMethod(typeof(ForbiddenCachePatch), nameof(BypassPostfix)) { priority = Priority.First });
        // Rebuild the target wrapper after patching PO's hooks to avoid an inlined old hook.
        h.Patch(target, postfix: new HarmonyMethod(typeof(ForbiddenCachePatch), nameof(RebuildMarker)) { priority = Priority.Last });
        Log.Message("[PO Multiplayer Compatibility] Performance Optimizer forbidden cache bypassed in multiplayer.");
    }

    internal static bool BypassPrefix(ref bool __result)
    {
        if (!MP.IsInMultiplayer) return true;
        __result = true; // PO's prefix allows the original forbidden check.
        return false;
    }
    internal static bool BypassPostfix() => !MP.IsInMultiplayer;
    internal static void RebuildMarker() { }
}
