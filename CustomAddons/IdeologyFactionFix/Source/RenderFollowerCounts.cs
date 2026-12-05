using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using MP = Multiplayer.Client.Multiplayer;

namespace IdeologyFactionFix;

// This cache is strictly scoped to a single map's dynamic draw call. It is
// used only by read-only role state, never by ticks or synchronized commands.
public static class RenderFollowerCounts
{
    [ThreadStatic] private static int depth;
    [ThreadStatic] private static Dictionary<(Ideo, Faction), int> counts;

    public static void Begin()
    {
        if (depth++ == 0) { counts ??= new(); counts.Clear(); }
    }
    public static void End()
    {
        if (depth > 0 && --depth == 0) counts.Clear();
    }
    public static void Invalidate() => counts?.Clear();
    public static int Read(Ideo ideo, Faction faction)
    {
        if (depth == 0) return ColonyScope.Count(ideo, faction);
        if (!MP.InInterface) { Invalidate(); return ColonyScope.Count(ideo, faction); }
        var key = (ideo, faction);
        if (!counts.TryGetValue(key, out int count)) counts[key] = count = ColonyScope.Count(ideo, faction);
        return count;
    }
}

[HarmonyPatch(typeof(DynamicDrawManager), nameof(DynamicDrawManager.DrawDynamicThings))]
static class RenderFollowerCountScope
{
    static void Prefix(out bool __state)
    {
        __state = ColonyScope.Enabled && MP.InInterface;
        if (__state) RenderFollowerCounts.Begin();
    }
    static Exception Finalizer(Exception __exception, bool __state)
    {
        if (__state) RenderFollowerCounts.End();
        return __exception;
    }
}
