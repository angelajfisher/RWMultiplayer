using System;
using HarmonyLib;
using Multiplayer.API;
using Verse.AI;
using Verse;
namespace PerformanceOptimizerMultiplayerFix
{
    internal static class MentalThresholdCachePatch
    {
        internal static void Install(Harmony h)
        {
            var t=AccessTools.TypeByName("PerformanceOptimizer.Optimization_MentalBreaker_BreakThresholdExtreme");
            if(t==null)return;
            var pre=AccessTools.DeclaredMethod(t,"Prefix");var post=AccessTools.DeclaredMethod(t,"Postfix");
            if(pre==null || post==null || pre.ReturnType!=typeof(bool) || post.ReturnType!=typeof(void))
                throw new InvalidOperationException("Unsupported PO mental threshold hooks.");
            var p=pre.GetParameters();var q=post.GetParameters();
            if(p.Length!=3 || q.Length!=2 || p[0].ParameterType!=typeof(MentalBreaker) || !p[1].IsOut || p[1].ParameterType.GetElementType()!=q[0].ParameterType || p[2].ParameterType!=typeof(float).MakeByRefType() || q[1].ParameterType!=p[2].ParameterType)
                throw new InvalidOperationException("Unsupported PO mental threshold signature.");
            h.Patch(pre,prefix:new HarmonyMethod(typeof(MentalThresholdCachePatch),nameof(BeforePrefix)){priority=Priority.First});
            h.Patch(post,prefix:new HarmonyMethod(typeof(MentalThresholdCachePatch),nameof(BeforePostfix)){priority=Priority.First});
            // Rebuild after hooking PO so Mono-inlined helpers cannot retain the old cache path.
            h.Patch(AccessTools.PropertyGetter(typeof(MentalBreaker),"BreakThresholdExtreme"),postfix:new HarmonyMethod(typeof(MentalThresholdCachePatch),nameof(PipelineMarker)));
            Log.Message("[PO Multiplayer Compatibility] Multiplayer extreme mental-break threshold bypasses PO cache; vanilla stat calculation and single-player caching retained.");
        }
        internal static bool BeforePrefix(ref bool __result)
        {if(!MP.IsInMultiplayer)return true;__result=true;return false;}
        internal static bool BeforePostfix()=>!MP.IsInMultiplayer;
        internal static void PipelineMarker(){}
    }
}
