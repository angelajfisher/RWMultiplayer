using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace MultifactionCompat.UIRethemed;

/// <summary>Per-colonist, per-task priorities ("pruning = 1") from [LFS] UI Rethemed - Work.</summary>
internal sealed class TaskChannel : StateChannel
{
    public override void Reverted(string key) => WorkBindings.MarkUiDirty();

    public override string Id => "work.tasks";

    public override bool TryInit(out string problem) => Available = WorkBindings.TryBind(out problem);

    private static object Component => WorkBindings.Component(WorkBindings.TaskPrioritiesOf);

    public override bool Active => Component != null;

    public override void Snapshot(Dictionary<string, string> into)
    {
        var component = Component;
        if (component == null) return;
        var map = (IDictionary)WorkBindings.TaskPrioritiesMap.GetValue(component);
        foreach (DictionaryEntry entry in map)
        {
            if (entry.Value == null || entry.Key is not string key) continue;
            var payload = WorkBindings.EncodeDays((IDictionary)WorkBindings.PawnTasksDict.GetValue(entry.Value));
            if (payload != null) into[key] = payload;
        }
    }

    public override void Write(string key, string payload)
    {
        var component = Component;
        var map = (IDictionary)WorkBindings.TaskPrioritiesMap.GetValue(component);
        if (payload == null)
            map.Remove(key);
        else
        {
            var tasks = map.Contains(key) ? map[key] : null;
            if (tasks == null)
            {
                tasks = Activator.CreateInstance(WorkBindings.PawnTasks);
                map[key] = tasks;
            }
            WorkBindings.DecodeDays<WorkGiverDef>(payload, (IDictionary)WorkBindings.PawnTasksDict.GetValue(tasks));
        }
        // The mod caches the PawnTasks it found for each pawn, including "none".
        ((IDictionary)WorkBindings.TaskPrioritiesByPawn.GetValue(component)).Clear();
    }

    public override void Applied(string key, string before, string after)
    {
        WorkBindings.MarkUiDirty();
        var pawn = WorkBindings.FindPawn(key);
        if (pawn?.workSettings == null) return;

        var workTypes = new HashSet<WorkTypeDef>();
        foreach (var name in WorkBindings.DefNames(before))
            if (DefDatabase<WorkGiverDef>.GetNamedSilentFail(name)?.workType is { } a) workTypes.Add(a);
        foreach (var name in WorkBindings.DefNames(after))
            if (DefDatabase<WorkGiverDef>.GetNamedSilentFail(name)?.workType is { } b) workTypes.Add(b);

        pawn.workSettings.Notify_UseWorkPrioritiesChanged();
        // The mod's own follow-up: re-order the pawn's work and end a current job its new settings forbid.
        // Done here, on every peer at the same tick, instead of in the UI on one machine.
        foreach (var workType in workTypes)
            WorkBindings.TasksReorder.Invoke(null, new[] { pawn, WorkBindings.TasksOf.Invoke(null, new object[] { workType }) });
    }
}

/// <summary>Per-colonist, per-hour work schedules ("timed" mode) from [LFS] UI Rethemed - Work.</summary>
internal sealed class HoursChannel : StateChannel
{
    public override void Reverted(string key) => WorkBindings.MarkUiDirty();

    public override string Id => "work.hours";

    public override bool TryInit(out string problem) => Available = WorkBindings.TryBind(out problem);

    private static object Component => WorkBindings.Component(WorkBindings.SchedulesOf);

    public override bool Active => Component != null;

    public override void Snapshot(Dictionary<string, string> into)
    {
        var component = Component;
        if (component == null) return;
        var map = (IDictionary)WorkBindings.SchedulesMap.GetValue(component);
        foreach (DictionaryEntry entry in map)
        {
            if (entry.Value == null || entry.Key is not string key) continue;
            var payload = WorkBindings.EncodeDays((IDictionary)WorkBindings.PawnHoursDict.GetValue(entry.Value));
            if (payload != null) into[key] = payload;
        }
    }

    public override void Write(string key, string payload)
    {
        var component = Component;
        var map = (IDictionary)WorkBindings.SchedulesMap.GetValue(component);
        if (payload == null)
            map.Remove(key);
        else
        {
            var hours = map.Contains(key) ? map[key] : null;
            if (hours == null)
            {
                hours = Activator.CreateInstance(WorkBindings.PawnHours);
                map[key] = hours;
            }
            WorkBindings.DecodeDays<WorkTypeDef>(payload, (IDictionary)WorkBindings.PawnHoursDict.GetValue(hours));
        }
        ((IDictionary)WorkBindings.SchedulesByPawn.GetValue(component)).Clear();
    }

    public override void Applied(string key, string before, string after)
    {
        WorkBindings.MarkUiDirty();
        var pawn = WorkBindings.FindPawn(key);
        if (pawn?.workSettings == null) return;

        pawn.workSettings.Notify_UseWorkPrioritiesChanged();
        var hours = WorkBindings.SchedulesFor.Invoke(WorkBindings.Component(WorkBindings.SchedulesOf), new object[] { pawn });
        // Make the current hour's priorities take effect now, like the mod does after an edit.
        if (hours != null) WorkBindings.SchedulesApplyNow.Invoke(null, new[] { pawn, hours });
    }
}

/// <summary>Which role templates each colonist follows, plus the priority scale the save was made at.</summary>
internal sealed class RolesChannel : StateChannel
{
    public override void Reverted(string key) => WorkBindings.MarkUiDirty();

    private const string ScaleKey = "#scale";

    public override string Id => "work.roles";

    public override bool TryInit(out string problem) => Available = WorkBindings.TryBind(out problem);

    private static object Component => WorkBindings.Component(WorkBindings.RolesOf);

    public override bool Active => Component != null;

    public override void Snapshot(Dictionary<string, string> into)
    {
        var component = Component;
        if (component == null) return;
        foreach (DictionaryEntry entry in (IDictionary)WorkBindings.RolesMap.GetValue(component))
            if (entry.Key is string key && entry.Value is string roles && roles.Length > 0)
                into[key] = roles;
        into[ScaleKey] = ((int)WorkBindings.RolesScale.GetValue(component)).ToString();
    }

    public override void Write(string key, string payload)
    {
        var component = Component;
        if (key == ScaleKey)
        {
            WorkBindings.RolesScale.SetValue(component, payload != null && int.TryParse(payload, out var scale) ? scale : 0);
            return;
        }

        var map = (IDictionary)WorkBindings.RolesMap.GetValue(component);
        if (payload == null) map.Remove(key);
        else map[key] = payload;
    }

    public override void Applied(string key, string before, string after) => WorkBindings.MarkUiDirty();
}

/// <summary>
/// Max / default / burning / interested priority. They are per-machine config, yet the simulation reads
/// them (new colonists' starting priorities, schedule clamping, the load-time rescale), so the host's
/// values are saved into the game and every player is forced onto them.
/// </summary>
internal sealed class SettingsChannel : StateChannel
{
    private const string Prefix = "work.settings.";

    public override string Id => "work.settings";

    public override bool TryInit(out string problem)
    {
        Available = WorkBindings.TryBind(out problem);
        if (Available) CaptureOwnConfig();
        return Available;
    }

    public override bool Active => SharedSettings.Instance != null && WorkBindings.ModSettings.GetValue(null) != null;

    private static object Local => WorkBindings.ModSettings.GetValue(null);

    public override void Snapshot(Dictionary<string, string> into)
    {
        var local = Local;
        foreach (var name in WorkBindings.SettingNames)
            into[name] = ((int)WorkBindings.SettingFields[name].GetValue(local)).ToString();
    }

    public override Dictionary<string, string> LoadBaseline()
    {
        var shared = SharedSettings.Instance;
        var view = new Dictionary<string, string>();
        if (shared == null) return view;
        foreach (var name in WorkBindings.SettingNames)
            if (shared.values.TryGetValue(Prefix + name, out var value)) view[name] = value;
        return view;
    }

    public override void Write(string key, string payload)
    {
        if (payload == null || !WorkBindings.SettingFields.TryGetValue(key, out var field)) return;
        var shared = SharedSettings.Instance;
        if (shared != null) shared.values[Prefix + key] = payload;
        if (int.TryParse(payload, out var value)) field.SetValue(Local, value);
    }

    public override void Applied(string key, string before, string after) => WorkBindings.MarkUiDirty();

    public override void GameChanged() => AdoptSharedValues(inSession: true);

    public override bool EnsureReady()
    {
        AdoptSharedValues(inSession: true);
        return FromHost(SharedSettings.Instance);
    }

    private const string SourceKey = Prefix + "#source";

    // The host's config as read at startup, before anything in this addon can touch the live settings.
    // Seeding uses this, never the live values, so a stray earlier write cannot become "the host's".
    private static Dictionary<string, string> ownConfig;

    private static bool FromHost(SharedSettings shared) =>
        shared is { seeded: true } && shared.values.TryGetValue(SourceKey, out var source) && source == "host";

    private static void CaptureOwnConfig()
    {
        if (ownConfig != null) return;
        var local = WorkBindings.ModSettings.GetValue(null);
        if (local == null) return;
        ownConfig = new Dictionary<string, string>();
        foreach (var name in WorkBindings.SettingNames)
            ownConfig[name] = ((int)WorkBindings.SettingFields[name].GetValue(local)).ToString();
    }

    /// <summary>
    /// Only a host seeds the saved values, from its own startup config, and only once a session frame is
    /// running (<paramref name="inSession"/>): while a save is still loading Multiplayer does not yet report
    /// the host as hosting. Everybody else takes the saved values. Values that were not seeded by a host
    /// (unmarked by an earlier build) are replaced by the host's. A non-host never seeds and never writes
    /// anything it did not get from a host's seed, so its own config is never overwritten by a guess.
    /// </summary>
    public static void AdoptSharedValues(bool inSession)
    {
        var shared = SharedSettings.Instance;
        if (shared == null || WorkBindings.ModSettings == null) return;
        var local = WorkBindings.ModSettings.GetValue(null);
        if (local == null) return;
        CaptureOwnConfig();

        if (inSession && !FromHost(shared) && MP.IsHosting && ownConfig != null)
            Seed(shared, ownConfig);
        if (!FromHost(shared)) return;

        foreach (var name in WorkBindings.SettingNames)
            if (shared.values.TryGetValue(Prefix + name, out var value) && int.TryParse(value, out var number))
                WorkBindings.SettingFields[name].SetValue(local, number);
    }

    private static void Seed(SharedSettings shared, Dictionary<string, string> from)
    {
        foreach (var name in WorkBindings.SettingNames)
            shared.values[Prefix + name] = from[name];
        shared.values[SourceKey] = "host";
        shared.seeded = true;
        Log.Message($"{StateSync.Tag} saved the host's Work priority settings into the game so all players share them: " +
                    string.Join(", ", WorkBindings.SettingNames.Select(n => n + "=" + shared.values[Prefix + n])) + ".");
    }
}
