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
