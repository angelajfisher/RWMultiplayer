using System;
using System.Linq;
using HarmonyLib;
using RimWorld;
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

        // The starting priorities (default / burning / interested) are per faction. StartFor is the only
        // place the simulation reads them, when a colonist's work settings are first created.
        harmony.Patch(WorkBindings.StartFor,
            prefix: new HarmonyMethod(typeof(WorkPatches), nameof(StartForPrefix)) { priority = Priority.First },
            finalizer: new HarmonyMethod(typeof(WorkPatches), nameof(StartForFinalizer)) { priority = Priority.Last });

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

    // Swap the live settings to the pawn's faction's values for the duration of the call and put them back.
    private static void StartForPrefix(Verse.Pawn pawn, out int[] __state)
    {
        __state = null;
        if (!MP.IsInMultiplayer) return;
        var values = SettingsChannel.FactionNames.Select(name => SettingsChannel.StoredFor(pawn?.Faction, name)).ToArray();
        if (values.Any(v => v == null)) return;

        var local = WorkBindings.ModSettings.GetValue(null);
        __state = new int[values.Length];
        for (int i = 0; i < values.Length; i++)
        {
            var field = WorkBindings.SettingFields[SettingsChannel.FactionNames[i]];
            __state[i] = (int)field.GetValue(local);
            field.SetValue(local, values[i].Value);
        }
    }

    private static void StartForFinalizer(int[] __state)
    {
        if (__state == null) return;
        var local = WorkBindings.ModSettings.GetValue(null);
        for (int i = 0; i < __state.Length; i++)
            WorkBindings.SettingFields[SettingsChannel.FactionNames[i]].SetValue(local, __state[i]);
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
