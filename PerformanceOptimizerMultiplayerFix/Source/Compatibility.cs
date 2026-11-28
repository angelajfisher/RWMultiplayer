using System;
using System.Reflection;
using HarmonyLib;
using Multiplayer.Client;
using RimWorld;
using Verse;
using MP = Multiplayer.Client.Multiplayer;

namespace PerformanceOptimizerMultiplayerFix;

public sealed class CompatibilityMod : Mod
{
    public CompatibilityMod(ModContentPack content) : base(content)
    {
        InitCompatibilityRepair.Install();
        LongEventHandler.ExecuteWhenFinished(() => Install());
    }
    public static void Install()
    {
        var harmony = new Harmony("angelajfisher.performanceoptimizer.roles");
        try
        {
            var gate = new HarmonyMethod(typeof(CompatibilityMod), nameof(BypassRoleThrottle));
            var marker = new HarmonyMethod(typeof(CompatibilityMod), nameof(RebuildMarker));
            foreach (var pair in new[] {
                ("PerformanceOptimizer.Optimization_Precept_RoleSingle_RecacheActivity",typeof(Precept_RoleSingle)),
                ("PerformanceOptimizer.Optimization_Precept_RoleMulti_RecacheActivity",typeof(Precept_RoleMulti)) })
            {
                var optimizer = AccessTools.TypeByName(pair.Item1);
                if (optimizer == null) continue;
                var prefix = AccessTools.DeclaredMethod(optimizer,"Prefix");
                var target = AccessTools.DeclaredMethod(pair.Item2,"RecacheActivity");
                if (prefix?.ReturnType != typeof(bool) || target == null) throw new MissingMethodException(pair.Item1+" Prefix/target changed");
                // Patch the optimizer's prefix then rebuild the target wrapper so
                // Mono cannot retain an inlined copy of the old prefix.
                harmony.Patch(prefix,prefix:gate);
                harmony.Patch(target,postfix:marker);
            }
            Log.Message("[PO Multiplayer Compatibility] Installed optional faction role-throttle guard.");
        }
        catch(Exception e)
        {
            harmony.UnpatchAll(harmony.Id);
            Log.Error("[PO Multiplayer Compatibility] Role guard failed; rolled back: "+e);
        }
    }
    public static bool BypassRoleThrottle(ref bool __result)
    {
        if (MP.Client == null || MP.game?.gameComp?.multifaction != true) return true;
        __result = true;
        return false;
    }
    public static void RebuildMarker() { }
}
