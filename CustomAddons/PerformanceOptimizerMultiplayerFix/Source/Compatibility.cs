using System;
using System.Reflection;
using HarmonyLib;
using Multiplayer.Client;
using RimWorld;
using Verse;
using UnityEngine;
using MP = Multiplayer.Client.Multiplayer;

namespace PerformanceOptimizerMultiplayerFix;

public sealed class CompatibilityMod : Mod
{
    public CompatibilityMod(ModContentPack content) : base(content)
    {
        ShadowVerify.StartLogMirror(); // first, so this mod's own startup lines are captured too
        InitCompatibilityRepair.Install();
        InvisibleCacheSafety.Register();
        SkillLearningCacheSafety.Register();
        if (Multiplayer.API.MP.enabled)
            Multiplayer.API.MP.RegisterSyncMethod(typeof(OptimizationControls), nameof(OptimizationControls.SetOptions));
        LongEventHandler.ExecuteWhenFinished(() =>
        {
            Install(); InvisibleCacheSafety.Install(); SkillLearningCacheSafety.Install(); RaidOptimization.Install(); MovementOptimization.Install(); EndlessHorizonReloadCache.Install();
            InstallBypass("sunlight", SunlightCachePatch.Install);
            InstallBypass("mood", MoodCachePatch.Install);
            InstallBypass("plants", PlantSocialCachePatch.InstallPlants);
            InstallBypass("socialmode", PlantSocialCachePatch.InstallSocial);
            InstallBypass("mentalthreshold", MentalThresholdCachePatch.Install);
            InstallBypass("hostility", HostilityCachePatch.Install);
            InstallBypass("forbidden", ForbiddenCachePatch.Install);
            // Last: local diagnostics observe the final patch set.
            ShadowVerify.Install();
        });
    }

    // Each cache bypass has its own Harmony instance so one failure rolls back only that bypass.
    static void InstallBypass(string name, Action<Harmony> install)
    {
        var harmony = new Harmony("angelajfisher.performanceoptimizer." + name);
        try { install(harmony); }
        catch (Exception e)
        { harmony.UnpatchAll(harmony.Id); Log.Error("[PO Multiplayer Compatibility] " + name.ToUpperInvariant() + " CACHE BYPASS FAILED (rolled back): " + e); }
    }
    public override string SettingsCategory() => "Multiplayer Performance Compatibility";
    public override void DoSettingsWindowContents(Rect rect)
    {
        var list = new Listing_Standard(); list.Begin(rect);
        var settings = OptimizationControls.Current;
        if (settings == null || MP.Client == null) list.Label("Load a multiplayer game to change the shared optimization settings.");
        else
        {
            bool raid = settings.raidWait, movement = settings.movement;
            list.CheckboxLabeled("Reduce assaulting raiders' wait-job target checks", ref raid, "Checks every 12 ticks instead of 4; may delay an automatic attack by up to 8 game ticks.");
            list.CheckboxLabeled("Reuse repeated floating-animal movement calculations", ref movement, "Reuses a movement speed only within one cell-cost calculation.");
            if (raid != settings.raidWait || movement != settings.movement) OptimizationControls.SetOptions(raid, movement);
        }
        list.GapLine();
        list.Label(ShadowVerify.LogPath != null
            ? "Shadow-verify diagnostics (this machine only) are writing " + ShadowVerify.LogPath
            : "Shadow-verify diagnostics (this machine only) are installed; the log is created once a multiplayer session ticks.");
        list.End();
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
