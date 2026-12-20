using System;
using System.Reflection;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace PerformanceOptimizerMultiplayerFix
{
    internal static class SunlightCachePatch
    {
        static Func<bool> inInterface;
        internal static void Install(Harmony h)
        {
            var type = AccessTools.TypeByName("PerformanceOptimizer.Optimization_GenCelestial_CurCelestialSunGlow");
            if (type == null) return;
            var prefix = AccessTools.DeclaredMethod(type, "Prefix");
            var postfix = AccessTools.DeclaredMethod(type, "Postfix");
            if (prefix == null || postfix == null || !prefix.IsStatic || !postfix.IsStatic ||
                prefix.ReturnType != typeof(bool) || postfix.ReturnType != typeof(void))
                throw new InvalidOperationException("Unsupported Performance Optimizer sunlight hooks.");
            var p = prefix.GetParameters(); var q = postfix.GetParameters();
            if (p.Length != 3 || q.Length != 2 || p[0].ParameterType != typeof(Map) ||
                !p[1].IsOut || !p[1].ParameterType.IsByRef || p[1].ParameterType.GetElementType() != q[0].ParameterType ||
                p[2].ParameterType != typeof(float).MakeByRefType() || q[1].ParameterType != typeof(float).MakeByRefType())
                throw new InvalidOperationException("Unsupported Performance Optimizer sunlight hook signature.");
            var core = AccessTools.TypeByName("Multiplayer.Client.Multiplayer");
            inInterface = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), AccessTools.PropertyGetter(core, "InInterface"));
            // Patch only the optimizer's hooks. Keep vanilla and other mods' sunlight
            // calculations, including post-processing, in the normal Harmony chain.
            h.Patch(prefix, prefix: new HarmonyMethod(typeof(SunlightCachePatch), nameof(BeforeCachePrefix)) { priority = Priority.First });
            h.Patch(postfix, prefix: new HarmonyMethod(typeof(SunlightCachePatch), nameof(BeforeCachePostfix)) { priority = Priority.First });
            // Rebuild the caller after patching the hooks: Mono may have already
            // inlined the tiny optimizer postfix into the existing Harmony wrapper.
            h.Patch(AccessTools.Method(typeof(GenCelestial), "CurCelestialSunGlow", new[] { typeof(Map) }),
                postfix: new HarmonyMethod(typeof(SunlightCachePatch), nameof(PipelineMarker)));
            Log.Message("[PO Multiplayer Compatibility] Performance Optimizer sunlight cache bypassed during multiplayer simulation/loading; UI and single-player caching retained.");
        }
        internal static void PipelineMarker() { }
        static bool Bypass => MP.IsInMultiplayer && !inInterface();
        internal static bool BeforeCachePrefix(ref bool __result)
        {
            if (!Bypass) return true;
            // This result belongs to PO's bool Prefix: true allows the original
            // sunlight calculation. Its cache state remains unused on this path.
            __result = true;
            return false;
        }
        internal static bool BeforeCachePostfix()
        {
            // Must bypass both hooks: PO's postfix otherwise overwrites the fresh
            // value with its cached value (or accesses an uninitialized state).
            return !Bypass;
        }
    }
}
