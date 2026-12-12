using System;
using HarmonyLib;
using Multiplayer.API;
using Verse;

namespace MultifactionCompat.UIRethemed;

/// <summary>Harmony hooks that keep the Work mod's own code from acting on one machine only.</summary>
internal static class WorkPatches
{
    public static void Install(Harmony harmony)
    {
        // The mod re-orders a colonist's work and ends their current job straight from UI code after
        // a per-task edit. That is a simulation change on one machine. The same follow-up now runs
        // when the synced edit is applied (TaskChannel.Applied), so skip the UI-time copy.
        harmony.Patch(WorkBindings.TasksReorder,
            prefix: new HarmonyMethod(typeof(WorkPatches), nameof(SkipUiTimeReorder)) { priority = Priority.First });

        // WorkRoles rescales every colonist's priorities on load when the saved scale differs from the
        // configured max. That has to use the shared max, so adopt the shared settings before it runs.
        foreach (var name in new[] { "LoadedGame", "StartedNewGame" })
        {
            var method = AccessTools.Method(WorkBindings.WorkRoles, name);
            if (method == null)
            {
                Log.Error($"{StateSync.Tag} WorkRoles.{name} not found; priority rescaling on load may differ between players.");
                continue;
            }
            harmony.Patch(method,
                prefix: new HarmonyMethod(typeof(WorkPatches), nameof(AdoptSettingsFirst)) { priority = Priority.First });
        }
    }

    private static bool SkipUiTimeReorder() => !(MP.IsInMultiplayer && MP.InInterface);

    private static void AdoptSettingsFirst()
    {
        try
        {
            if (MP.IsInMultiplayer) SettingsChannel.AdoptSharedValues(inSession: false);
        }
        catch (Exception e)
        {
            Log.Error($"{StateSync.Tag} could not apply the shared Work settings before load: {e}");
        }
    }
}
