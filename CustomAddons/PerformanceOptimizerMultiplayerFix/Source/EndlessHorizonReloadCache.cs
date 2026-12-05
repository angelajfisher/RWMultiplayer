using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Multiplayer.Client;
using Verse;

namespace PerformanceOptimizerMultiplayerFix;

// Endless Horizon caches its expensive map-edge ring reconstruction in a
// ConditionalWeakTable keyed by Map object identity. Multiplayer's join-point
// snapshot does a full save+reload to get a clean, deterministic byte stream,
// which creates brand new Map objects with the same uniqueID but a different
// identity. That cache miss forces Endless Horizon to redo its full generation
// replay (the "(first build)" log line, 250ms-1s per map) on every single join
// point, even though the underlying terrain/seed is byte-identical to what was
// just cached before the reload.
// This carries the cache entry forward across the reload by uniqueID instead of
// object identity, so the ring is only ever built once per map, not once per
// join point. Endless Horizon's own code still re-validates ring width on access,
// so a stale or mismatched entry is harmless - it just rebuilds as before.
internal static class EndlessHorizonReloadCache
{
    static FieldInfo cacheField;
    static MethodInfo tryGetValue;
    static MethodInfo addOrUpdate;

    [ThreadStatic] static Dictionary<int, object> carried;

    internal static void Install()
    {
        try
        {
            var genReconType = AccessTools.TypeByName("EndlessHorizon.GenReconstruction");
            if (genReconType == null) return;

            cacheField = AccessTools.Field(genReconType, "cache");
            if (cacheField == null || !cacheField.IsStatic)
                throw new MissingFieldException("Endless Horizon cache field changed");

            var cwtType = cacheField.FieldType;
            tryGetValue = cwtType.GetMethod("TryGetValue");
            addOrUpdate = cwtType.GetMethod("AddOrUpdate");
            if (tryGetValue == null || addOrUpdate == null)
                throw new MissingMethodException("Endless Horizon cache shape changed");

            var loadMethod = AccessTools.Method(typeof(SaveLoad), nameof(SaveLoad.LoadInMainThread));

            var harmony = new Harmony("angelajfisher.performanceoptimizer.endlesshorizonreload");
            harmony.Patch(loadMethod,
                prefix: new HarmonyMethod(typeof(EndlessHorizonReloadCache), nameof(BeforeReload)),
                postfix: new HarmonyMethod(typeof(EndlessHorizonReloadCache), nameof(AfterReload)));

            Log.Message("[PO Multiplayer Compatibility] Endless Horizon ring-generation cache now survives multiplayer join-point reloads instead of rebuilding from scratch.");
        }
        catch (Exception e)
        {
            Log.Error("[PO Multiplayer Compatibility] Could not install Endless Horizon reload-cache carry-over: " + e);
        }
    }

    internal static void BeforeReload()
    {
        carried = null;
        var cwt = cacheField.GetValue(null);
        if (cwt == null) return;

        Dictionary<int, object> snapshot = null;
        foreach (var map in Find.Maps)
        {
            var args = new object[] { map, null };
            if ((bool)tryGetValue.Invoke(cwt, args))
            {
                snapshot ??= new Dictionary<int, object>();
                snapshot[map.uniqueID] = args[1];
            }
        }
        carried = snapshot;
    }

    internal static void AfterReload()
    {
        var snapshot = carried;
        carried = null;
        if (snapshot == null) return;

        var cwt = cacheField.GetValue(null);
        if (cwt == null) return;

        foreach (var map in Find.Maps)
        {
            if (snapshot.TryGetValue(map.uniqueID, out var value))
                addOrUpdate.Invoke(cwt, new object[] { map, value });
        }
    }
}
