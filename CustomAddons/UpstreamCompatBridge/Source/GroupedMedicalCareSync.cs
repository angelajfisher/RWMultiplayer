using System;
using System.Reflection;
using HarmonyLib;
using Multiplayer.API;
using Multiplayer.Client;
using RimWorld;
using Verse;

namespace UpstreamCompatBridge;

// Grouped Pawns Lists writes medical care directly rather than invoking the
// vanilla dropdown watched by Multiplayer. Watch each actual group member.
internal static class GroupedMedicalCareSync
{
    internal static bool RequiresUpstreamFix { get; private set; }

    internal static void InstallIfNeeded()
    {
        if (!MP.enabled) return;
        var type = AccessTools.TypeByName("PawnTableGrouped.GroupColumnWorker_MedicalCare");
        if (type == null) return;
        // Keep the removal notice conservative until an upstream sync is verifiable.
        RequiresUpstreamFix = true;
        var harmony = new Harmony("angelajfisher.upstreamcompatbridge.groupedmedicalcare");
        try
        {
            MethodInfo target = AccessTools.DeclaredMethod(type, "SetValue", new[] { typeof(Pawn), typeof(object), typeof(PawnTable) });
            if (target == null || target.ReturnType != typeof(void))
                throw new MissingMethodException("Grouped Pawns Lists medical-care setter changed");
            harmony.Patch(target,
                prefix: new HarmonyMethod(typeof(GroupedMedicalCareSync), nameof(Begin)) { priority = Priority.First },
                finalizer: new HarmonyMethod(typeof(GroupedMedicalCareSync), nameof(End)) { priority = Priority.Last });
            Log.Message("[Upstream Compat Bridge] Grouped Pawns Lists medical-care changes use Multiplayer's synchronized pawn setting.");
        }
        catch (Exception e)
        {
            harmony.UnpatchAll(harmony.Id);
            Log.Error("[Upstream Compat Bridge] Grouped medical-care synchronization failed: " + e);
        }
    }

    static void Begin(Pawn pawn, ref bool __state)
    {
        __state = false;
        if (!MP.IsInMultiplayer || !MP.InInterface || pawn?.playerSettings == null) return;
        SyncFieldUtil.FieldWatchPrefix();
        __state = true;
        SyncFields.SyncMedCare.Watch(pawn);
    }

    static Exception End(Exception __exception, bool __state)
    {
        if (__state) SyncFieldUtil.FieldWatchPostfix();
        return __exception;
    }
}
