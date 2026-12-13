using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MultifactionCompat.UIRethemed;

/// <summary>
/// Reflection bindings to [LFS] UI Rethemed - Work. The mod ships only as a compiled Workshop DLL, so
/// everything is looked up by name once at startup. If an update renames something we depend on, the
/// affected channel reports exactly what is missing instead of silently going out of sync.
/// </summary>
internal static class WorkBindings
{
    public const string Namespace = "UIRethemed.Work.";

    public static Type TaskPriorities, PawnTasks, WorkSchedules, PawnHours, WorkRoles, Tasks, WorkData, Templates, Mod, Priorities;
    public static FieldInfo TaskPrioritiesMap, TaskPrioritiesByPawn, PawnTasksDict;
    public static FieldInfo SchedulesMap, SchedulesByPawn, PawnHoursDict;
    public static FieldInfo RolesMap, RolesScale;
    public static FieldInfo ModSettings;
    public static PropertyInfo TaskPrioritiesOf, SchedulesOf, RolesOf;
    public static MethodInfo StartFor, SchedulesFor, SchedulesApplyNow, TasksOf, TasksReorder, WorkDataSetDirty, TemplatesSetDirty;

    public static readonly string[] SettingNames = { "maxPriority", "defaultPriority", "burningPriority", "interestedPriority" };
    public static readonly Dictionary<string, FieldInfo> SettingFields = new();

    public static bool Present => AccessTools.TypeByName(Namespace + "TaskPriorities") != null;

    private static bool bound;
    private static string bindProblem;

    public static bool TryBind(out string problem)
    {
        if (bound) { problem = bindProblem; return bindProblem == null; }
        bound = true;
        problem = bindProblem = Bind();
        return bindProblem == null;
    }

    private static string Bind()
    {
        string missing = null;
        T Need<T>(T value, string what) where T : class
        {
            if (value == null) missing ??= what;
            return value;
        }

        TaskPriorities = Need(AccessTools.TypeByName(Namespace + "TaskPriorities"), "type TaskPriorities");
        PawnTasks = Need(AccessTools.TypeByName(Namespace + "PawnTasks"), "type PawnTasks");
        WorkSchedules = Need(AccessTools.TypeByName(Namespace + "WorkSchedules"), "type WorkSchedules");
        PawnHours = Need(AccessTools.TypeByName(Namespace + "PawnHours"), "type PawnHours");
        WorkRoles = Need(AccessTools.TypeByName(Namespace + "WorkRoles"), "type WorkRoles");
        Tasks = Need(AccessTools.TypeByName(Namespace + "Tasks"), "type Tasks");
        WorkData = Need(AccessTools.TypeByName(Namespace + "WorkData"), "type WorkData");
        Templates = Need(AccessTools.TypeByName(Namespace + "Templates"), "type Templates");
        Mod = Need(AccessTools.TypeByName(Namespace + "UIRethemedWorkMod"), "type UIRethemedWorkMod");
        Priorities = Need(AccessTools.TypeByName(Namespace + "Priorities"), "type Priorities");
        if (missing != null) return missing;

        TaskPrioritiesMap = Need(AccessTools.Field(TaskPriorities, "priorities"), "TaskPriorities.priorities");
        TaskPrioritiesByPawn = Need(AccessTools.Field(TaskPriorities, "byPawn"), "TaskPriorities.byPawn");
        TaskPrioritiesOf = Need(AccessTools.Property(TaskPriorities, "Of"), "TaskPriorities.Of");
        PawnTasksDict = Need(AccessTools.Field(PawnTasks, "tasks"), "PawnTasks.tasks");
        SchedulesMap = Need(AccessTools.Field(WorkSchedules, "schedules"), "WorkSchedules.schedules");
        SchedulesByPawn = Need(AccessTools.Field(WorkSchedules, "byPawn"), "WorkSchedules.byPawn");
        SchedulesOf = Need(AccessTools.Property(WorkSchedules, "Of"), "WorkSchedules.Of");
        SchedulesFor = Need(AccessTools.Method(WorkSchedules, "For", new[] { typeof(Pawn) }), "WorkSchedules.For(Pawn)");
        SchedulesApplyNow = Need(AccessTools.Method(WorkSchedules, "ApplyNow", new[] { typeof(Pawn), PawnHours }), "WorkSchedules.ApplyNow(Pawn, PawnHours)");
        PawnHoursDict = Need(AccessTools.Field(PawnHours, "jobs"), "PawnHours.jobs");
        RolesMap = Need(AccessTools.Field(WorkRoles, "roles"), "WorkRoles.roles");
        RolesScale = Need(AccessTools.Field(WorkRoles, "scale"), "WorkRoles.scale");
        RolesOf = Need(AccessTools.Property(WorkRoles, "Of"), "WorkRoles.Of");
        TasksOf = Need(AccessTools.Method(Tasks, "Of", new[] { typeof(WorkTypeDef) }), "Tasks.Of(WorkTypeDef)");
        TasksReorder = Need(AccessTools.Method(Tasks, "Reorder"), "Tasks.Reorder");
        WorkDataSetDirty = Need(AccessTools.Method(WorkData, "SetDirty"), "WorkData.SetDirty");
        TemplatesSetDirty = Need(AccessTools.Method(Templates, "SetDirty"), "Templates.SetDirty");
        ModSettings = Need(AccessTools.Field(Mod, "Settings"), "UIRethemedWorkMod.Settings");
        StartFor = Need(AccessTools.Method(Priorities, "StartFor", new[] { typeof(Pawn), typeof(WorkTypeDef) }), "Priorities.StartFor(Pawn, WorkTypeDef)");
        if (missing != null) return missing;

        var settingsType = ModSettings.FieldType;
        foreach (var name in SettingNames)
        {
            var field = Need(AccessTools.Field(settingsType, name), "setting " + name);
            if (field != null) SettingFields[name] = field;
        }

        return missing;
    }

    public static object Component(PropertyInfo of) => Current.Game == null ? null : of.GetValue(null);

    public static void MarkUiDirty()
    {
        try { WorkDataSetDirty.Invoke(null, null); } catch { /* UI cache only */ }
        try { TemplatesSetDirty.Invoke(null, null); } catch { /* UI cache only */ }
    }

    /// <summary>Resolves "Thing_Human12345" style load ids without scanning every pawn.</summary>
    public static Pawn FindPawn(string uniqueLoadId)
    {
        int end = uniqueLoadId.Length;
        int start = end;
        while (start > 0 && char.IsDigit(uniqueLoadId[start - 1])) start--;
        if (start == end || !int.TryParse(uniqueLoadId.Substring(start), out var id)) return null;
        return Multiplayer.API.MP.TryGetThingById(id, out var thing) ? thing as Pawn : null;
    }

    public static string EncodeDay(int[] day)
    {
        var chars = new char[day.Length];
        for (int i = 0; i < day.Length; i++)
            chars[i] = day[i] < 0 ? '-' : (char)('0' + Math.Min(9, day[i]));
        return new string(chars);
    }

    public static int[] DecodeDay(string text)
    {
        if (text == null || text.Length != 24) return null;
        var day = new int[24];
        for (int i = 0; i < 24; i++)
            day[i] = text[i] == '-' ? -1 : Math.Max(0, Math.Min(9, text[i] - '0'));
        return day;
    }

    /// <summary>"defName=<24 chars>;..." sorted so equal state always gives the same text.</summary>
    public static string EncodeDays(IDictionary map)
    {
        var parts = new List<string>(map.Count);
        foreach (DictionaryEntry entry in map)
        {
            if (entry.Key is Def def && entry.Value is int[] day)
                parts.Add(def.defName + "=" + EncodeDay(day));
        }
        if (parts.Count == 0) return null;
        parts.Sort(StringComparer.Ordinal);
        return string.Join(";", parts);
    }

    public static void DecodeDays<TDef>(string payload, IDictionary into) where TDef : Def, new()
    {
        into.Clear();
        if (payload == null) return;
        foreach (var part in payload.Split(';'))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0) continue;
            var def = DefDatabase<TDef>.GetNamedSilentFail(part.Substring(0, eq));
            var day = DecodeDay(part.Substring(eq + 1));
            if (def != null && day != null) into[def] = day;
        }
    }

    public static IEnumerable<string> DefNames(string payload)
    {
        if (payload == null) yield break;
        foreach (var part in payload.Split(';'))
        {
            int eq = part.IndexOf('=');
            if (eq > 0) yield return part.Substring(0, eq);
        }
    }
}
