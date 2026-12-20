using System;
using HarmonyLib;
using Multiplayer.API;
using Multiplayer.Client.Patches;
using RimWorld;
using Verse;

namespace MultifactionCompat.UIRethemed;

// UI Rethemed runs deferred rendering initialization while InInterface is false.
internal static class LoadingStatueIds
{
    [ThreadStatic] private static int loadingDepth;
    internal struct Scope { internal bool Active; internal bool Previous; }

    internal static void Install(Harmony harmony)
    {
        var type = AccessTools.TypeByName("UIRethemed.LoadingScreen.FinishingWork");
        if (type == null) return;
        var run = AccessTools.DeclaredMethod(type, "RunSlice");
        var statue = AccessTools.DeclaredMethod(typeof(CompStatue), "InitFakePawn");
        if (run == null || statue == null) throw new MissingMethodException("UI Rethemed RunSlice or CompStatue.InitFakePawn");
        harmony.Patch(run, prefix: new HarmonyMethod(typeof(LoadingStatueIds), nameof(Enter)) { priority = Priority.First },
            finalizer: new HarmonyMethod(typeof(LoadingStatueIds), nameof(Exit)) { priority = Priority.Last });
        harmony.Patch(statue, prefix: new HarmonyMethod(typeof(LoadingStatueIds), nameof(Begin)) { priority = Priority.First },
            finalizer: new HarmonyMethod(typeof(LoadingStatueIds), nameof(End)) { priority = Priority.Last });
        Log.Message("[MP Multifaction Compat] UI Rethemed loading-screen statue previews use local IDs.");
    }

    private static void Enter(out bool __state) { __state = true; loadingDepth++; }
    private static void Exit(bool __state) { if (__state) loadingDepth--; }
    private static void Begin(out Scope __state)
    {
        __state = default;
        if (loadingDepth == 0 || !MP.IsInMultiplayer) return;
        __state = new Scope { Active = true, Previous = UniqueIdsPatch.useLocalIdsOverride };
        UniqueIdsPatch.useLocalIdsOverride = true;
    }
    private static void End(Scope __state)
    {
        if (__state.Active) UniqueIdsPatch.useLocalIdsOverride = __state.Previous;
    }
}
