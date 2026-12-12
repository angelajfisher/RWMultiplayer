using System;
using System.Reflection;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace MultifactionCompat.UIRethemed;

/// <summary>
/// [LFS] UI Rethemed - Schedule writes every hour through Pawn_TimetableTracker.SetAssignment, which
/// Multiplayer already syncs, so the schedule itself is safe. What breaks is the mod's own feedback:
/// it checks "did the hour change?" right after the call, but a synced call is only queued, so the
/// answer is always no. The edit then never reaches undo history, the confirm sound is skipped, and
/// its template matching is not refreshed. This tells the mod that a queued edit counts as a change.
/// </summary>
internal static class SchedulePatches
{
    private const string Namespace = "UIRethemed.Schedule.";
    private static bool queued;
    private static MethodBase historyChanged, touched;

    public static bool Present => AccessTools.TypeByName(Namespace + "ScheduleEdits") != null;

    public static void Install(Harmony harmony)
    {
        var edits = AccessTools.TypeByName(Namespace + "ScheduleEdits");
        var history = AccessTools.TypeByName(Namespace + "ScheduleHistory");
        var set = edits == null ? null : AccessTools.Method(edits, "Set");
        historyChanged = history == null ? null : AccessTools.Method(history, "Changed");
        touched = edits == null ? null : AccessTools.Method(edits, "Touched");
        if (set == null || historyChanged == null || touched == null)
        {
            Log.Error($"{StateSync.Tag} UI Rethemed - Schedule changed shape; schedule edits still sync, but undo and template highlighting may not update.");
            return;
        }

        harmony.Patch(set,
            prefix: new HarmonyMethod(typeof(SchedulePatches), nameof(SetPrefix)),
            postfix: new HarmonyMethod(typeof(SchedulePatches), nameof(SetPostfix)));
        harmony.Patch(AccessTools.Method(typeof(Pawn_TimetableTracker), nameof(Pawn_TimetableTracker.SetAssignment)),
            postfix: new HarmonyMethod(typeof(SchedulePatches), nameof(SetAssignmentPostfix)) { priority = Priority.Last });
    }

    private static void SetPrefix() => queued = false;

    // Runs after Multiplayer has queued (and cancelled) the call: the hour still has its old value.
    private static void SetAssignmentPostfix(Pawn_TimetableTracker __instance, int hour, TimeAssignmentDef assignment)
    {
        if (MP.IsInMultiplayer && MP.InInterface && __instance.GetAssignment(hour) != assignment)
            queued = true;
    }

    private static void SetPostfix(ref bool __result)
    {
        if (!queued || __result) return;
        queued = false;
        try
        {
            historyChanged.Invoke(null, null);
            touched.Invoke(null, null);
            __result = true;
        }
        catch (Exception e)
        {
            Log.Warning($"{StateSync.Tag} could not record a queued schedule edit in the mod's history: {e.Message}");
        }
    }
}
