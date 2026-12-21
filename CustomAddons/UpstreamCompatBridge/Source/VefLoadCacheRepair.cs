using System;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Multiplayer.Client;
using Multiplayer.Client.Saving;
using Multiplayer.Client.AsyncTime;
using RimWorld;
using Verse;
using MP = Multiplayer.API.MP;

namespace UpstreamCompatBridge;

// VEF refuses to populate scaling data on the asynchronous loading thread.
// Rebuild it on the main thread before clearing dependent health caches.
internal static class VefLoadCacheRepair
{
    static Func<Pawn, object> getData;
    static MethodInfo regenerate;
    static Game lastRefreshed;
    internal static bool RequiresUpstreamFix { get; private set; }

    internal static void InstallIfNeeded()
    {
        var scaling = AccessTools.TypeByName("VEF.AestheticScaling.PawnScaling");
        if (scaling == null) return;
        // Conservative: no reliable upstream marker exists for this ordering fix.
        RequiresUpstreamFix = true;
        var harmony = new Harmony("angelajfisher.upstreamcompatbridge.vefload");
        try { Install(harmony, scaling); }
        catch (Exception e)
        {
            harmony.UnpatchAll(harmony.Id);
            Log.Error("[Upstream Compat Bridge] Failed to install VEF load cache repair: " + e);
        }
    }

    static void Install(Harmony harmony, Type scaling)
    {
        var accessor = AccessTools.DeclaredMethod(scaling, "ScalingDataField", new[] { typeof(Pawn) });
        if (accessor == null || !accessor.ReturnType.IsByRef)
            throw new MissingMethodException("VEF scaling data accessor changed");
        var dataType = accessor.ReturnType.GetElementType();
        if (dataType == null || dataType.IsValueType)
            throw new InvalidOperationException("VEF scaling data is no longer a reference type");
        regenerate = AccessTools.DeclaredMethod(dataType, "RegenerateCache", Type.EmptyTypes);
        if (regenerate == null || regenerate.ReturnType != typeof(bool))
            throw new MissingMethodException("VEF scaling cache regeneration changed");
        var reader = new DynamicMethod("ReadVefScalingData", typeof(object), new[] { typeof(Pawn) }, typeof(VefLoadCacheRepair).Module, true);
        var il = reader.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call, accessor);
        il.Emit(OpCodes.Ldind_Ref);
        il.Emit(OpCodes.Ret);
        getData = (Func<Pawn, object>)reader.CreateDelegate(typeof(Func<Pawn, object>));
        var hook = new HarmonyMethod(typeof(VefLoadCacheRepair), nameof(Refresh)) { priority = Priority.Last };
        harmony.Patch(AccessTools.Method(typeof(SaveLoad), nameof(SaveLoad.LoadInMainThread)), postfix: hook);
        harmony.Patch(AccessTools.Method(typeof(Loader), "PostLoad"), prefix: hook);
        // LoadPatch queues a real initialization tick before Loader.PostLoad on
        // asynchronous joins, so the refresh must also precede that first tick.
        harmony.Patch(AccessTools.Method(typeof(AsyncWorldTimeComp), nameof(AsyncWorldTimeComp.Tick)), prefix: hook);
        harmony.Patch(AccessTools.Method(typeof(AsyncTimeComp), nameof(AsyncTimeComp.Tick)), prefix: hook);
        Log.Message("[Upstream Compat Bridge] VEF scaling and dependent health caches will be refreshed after multiplayer loads.");
    }

    static void Refresh()
    {
        if (Current.Game == null || ReferenceEquals(lastRefreshed, Current.Game) || !MP.IsInMultiplayer || Scribe.mode != LoadSaveMode.Inactive) return;
        lastRefreshed = Current.Game;
        int refreshed = 0, failed = 0;
        foreach (var pawn in PawnsFinder.All_AliveOrDead.ToArray())
        {
            if (pawn?.health?.hediffSet == null || pawn.health.capacities == null) continue;
            try
            {
                var data = getData(pawn);
                if (data == null || !(bool)regenerate.Invoke(data, null)) { failed++; continue; }
                // DirtyCache clears pain, bleed rate and capacity caches together; all three
                // divide by HealthScale. DirtyPainCache alone would leave bleed rate stale.
                pawn.health.hediffSet.DirtyCache();
                refreshed++;
            }
            catch (Exception e)
            {
                failed++;
                Log.Error("[Upstream Compat Bridge] Failed to refresh VEF scaling for " + pawn + ": " + e);
            }
        }
        Log.Message($"[Upstream Compat Bridge] Refreshed VEF scaling and health caches for {refreshed} pawns; {failed} failed.");
    }
}
