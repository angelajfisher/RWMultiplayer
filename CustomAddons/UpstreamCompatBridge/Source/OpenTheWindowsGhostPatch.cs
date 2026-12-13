using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace UpstreamCompatBridge;

// Open The Windows (no 1.7 build; it runs on its 1.6 folder through version fallback) draws a selected
// window's lit/visible area from PlaceWorker_Window.DrawGhost with
//     (thing as Building_Window).EffectArea
// and EffectArea itself reads this.Map.cellIndices. A selected thing that carries the place worker but is
// not an Open The Windows Building_Window, or a window with no map (despawned, stale selection), makes
// that line throw. DrawGhost is called every frame from the selection overlay, so the log filled with
// one NullReferenceException per frame (991 in one minute, 2026-12-12). This is a bug in the mod's own
// code, not a structural mismatch with Multiplayer, so it should go away if the mod ships a fix
// (bridge-category).
internal static class OpenTheWindowsGhostPatch
{
    internal static bool RequiresUpstreamFix { get; private set; }

    static Type windowType;

    internal static void InstallIfNeeded()
    {
        var worker = AccessTools.TypeByName("OpenTheWindows.PlaceWorker_Window");
        windowType = AccessTools.TypeByName("OpenTheWindows.Building_Window");
        if (worker == null || windowType == null) return;

        var method = AccessTools.DeclaredMethod(worker, "DrawGhost");
        if (method == null || method.GetParameters().Length != 5 || method.GetParameters()[4].Name != "thing")
        {
            Log.Warning("[Upstream Compat Bridge] Open The Windows changed PlaceWorker_Window.DrawGhost; the selection-overlay guard was not installed.");
            return;
        }

        RequiresUpstreamFix = true;
        var harmony = new Harmony("angelajfisher.upstreamcompatbridge.openthewindows");
        try
        {
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(OpenTheWindowsGhostPatch), nameof(Prefix)));
            Log.Message("[Upstream Compat Bridge] Open The Windows selection overlay tolerates things that are not windows or have no map.");
        }
        catch (Exception e)
        {
            harmony.UnpatchAll(harmony.Id);
            Log.Error("[Upstream Compat Bridge] Open The Windows selection-overlay patch failed and was rolled back: " + e);
        }
    }

    // Blueprints and placement ghosts (thing == null) use the mod's own geometry and are fine. A placed
    // thing is drawn only if it really is a window that is on a map.
    internal static bool Prefix(Thing thing)
    {
        if (thing == null || thing is Blueprint) return true;
        return windowType.IsInstanceOfType(thing) && thing.Spawned && thing.Map != null;
    }
}
