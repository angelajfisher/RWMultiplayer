using System;
using System.Reflection;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace PerformanceOptimizerMultiplayerFix
{
    internal static class MoodCachePatch
    {
        static Func<bool> inInterface;
        internal static void Install(Harmony h)
        {
            var type = AccessTools.TypeByName("PerformanceOptimizer.Optimization_ThoughtHandler_TotalMoodOffset");
            var core = AccessTools.TypeByName("Multiplayer.Client.Multiplayer");
            inInterface = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), AccessTools.PropertyGetter(core, "InInterface"));
            // Vanilla instant mood has its own one-tick cache. UI queries may
            // calculate it; restore that cache so rendering cannot seed simulation.
            h.Patch(AccessTools.PropertyGetter(typeof(Need_Mood), "CurInstantLevel"),
                prefix: new HarmonyMethod(typeof(MoodCachePatch), nameof(BeforeInstantMood)) { priority=Priority.First },
                finalizer: new HarmonyMethod(typeof(MoodCachePatch), nameof(AfterInstantMood)) { priority=Priority.Last });
            if (type == null) return;
            var prefix = AccessTools.DeclaredMethod(type, "Prefix");
            var postfix = AccessTools.DeclaredMethod(type, "Postfix");
            if (prefix == null || postfix == null || !prefix.IsStatic || !postfix.IsStatic ||
                prefix.ReturnType != typeof(bool) || postfix.ReturnType != typeof(void))
                throw new InvalidOperationException("Unsupported Performance Optimizer mood hooks.");
            var p = prefix.GetParameters(); var q = postfix.GetParameters();
            if (p.Length != 3 || q.Length != 2 || p[0].ParameterType != typeof(ThoughtHandler) ||
                !p[1].IsOut || !p[1].ParameterType.IsByRef || p[1].ParameterType.GetElementType() != q[0].ParameterType ||
                p[2].ParameterType != typeof(float).MakeByRefType() || q[1].ParameterType != typeof(float).MakeByRefType())
                throw new InvalidOperationException("Unsupported Performance Optimizer mood hook signature.");

            // Patch only the optimizer's hooks. Keep vanilla and other mods' mood
            // calculations, including post-processing, in the normal Harmony chain.
            h.Patch(prefix, prefix: new HarmonyMethod(typeof(MoodCachePatch), nameof(BeforeCachePrefix)) { priority = Priority.First });
            h.Patch(postfix, prefix: new HarmonyMethod(typeof(MoodCachePatch), nameof(BeforeCachePostfix)) { priority = Priority.First });
            // Rebuild the caller after patching the hooks: Mono may have already
            // inlined the tiny optimizer postfix into the existing Harmony wrapper.
            h.Patch(AccessTools.Method(typeof(ThoughtHandler), "TotalMoodOffset", Type.EmptyTypes),
                postfix: new HarmonyMethod(typeof(MoodCachePatch), nameof(PipelineMarker)));
            Log.Message("[PO Multiplayer Compatibility] Performance Optimizer mood cache bypassed during multiplayer simulation/loading; UI and single-player caching retained.");
        }
        internal struct InstantState { internal bool Active; internal int Tick; internal float Value; }
        internal static void BeforeInstantMood(int ___lastInstantMoodCheckTick,float ___lastInstantMood,out InstantState __state)
        {
            __state=default;
            if(MP.IsInMultiplayer && inInterface())
                __state=new InstantState { Active=true,Tick=___lastInstantMoodCheckTick,Value=___lastInstantMood };
        }
        internal static void AfterInstantMood(ref int ___lastInstantMoodCheckTick,ref float ___lastInstantMood,InstantState __state)
        {
            if(!__state.Active) return;
            ___lastInstantMoodCheckTick=__state.Tick;___lastInstantMood=__state.Value;
        }
        internal static void PipelineMarker() { }
        static bool Bypass => MP.IsInMultiplayer && !inInterface();
        internal static bool BeforeCachePrefix(ref bool __result)
        {
            if (!Bypass) return true;
            // This result belongs to PO's bool Prefix: true allows the original
            // mood calculation. Its cache state remains unused on this path.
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
