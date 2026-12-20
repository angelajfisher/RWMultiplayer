using System;
using System.Linq;
using HarmonyLib;
using Verse;

namespace MultifactionCompat.UIRethemed;

/// <summary>
/// Multiplayer compatibility for the whole [LFS] UI Rethemed series. See the "UI Rethemed series"
/// section of the README for the per-mod review (what each mod writes, what is synced here, and what
/// was checked and left alone). Called once from <see cref="MultifactionCompatMod"/> after startup.
/// </summary>
internal static class UIRethemedModule
{
    public const string HarmonyId = MultifactionCompatMod.HarmonyId + ".uirethemed";

    public static void Initialize()
    {
        var harmony = new Harmony(HarmonyId);
        // Registered even when no UI Rethemed mod is loaded so every player's sync handler list matches.
        Step("state sync", () => StateSync.Install(harmony));
        // Independent steps: one failing must not skip the others (a failed Schedule patch once also
        // skipped the component audit).
        Step("Work", () => InstallWork(harmony));
        Step("Schedule", () => InstallSchedule(harmony));
        Step("loading-screen statue IDs", () => LoadingStatueIds.Install(harmony));
        Step("component audit", ComponentAudit.Run);
    }

    private static void Step(string name, Action action)
    {
        try { action(); }
        catch (Exception e) { Log.Error($"{StateSync.Tag} {name} startup failed: {e}"); }
    }

    private static void InstallWork(Harmony harmony)
    {
        if (!WorkBindings.Present) return;

        StateSync.Register(new TaskChannel());
        StateSync.Register(new HoursChannel());
        StateSync.Register(new RolesChannel());
        StateSync.Register(new SettingsChannel());
        if (!WorkBindings.TryBind(out var problem))
        {
            Log.Error($"{StateSync.Tag} UI Rethemed - Work: {problem}. Per-task priorities, timed schedules, roles and the shared priority settings will NOT sync.");
            return;
        }

        WorkPatches.Install(harmony);
        Log.Message($"{StateSync.Tag} UI Rethemed - Work: syncing {string.Join(", ", StateSync.Channels.Select(c => c.Id))}.");
    }

    private static void InstallSchedule(Harmony harmony)
    {
        if (!SchedulePatches.Present) return;
        SchedulePatches.Install(harmony);
        Log.Message($"{StateSync.Tag} UI Rethemed - Schedule: queued edits count as changes for undo and template matching.");
    }
}
