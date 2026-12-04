using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using HarmonyLib;
using Multiplayer.Client.Factions;
using Multiplayer.Client.Util;
using Multiplayer.Common;
using RimWorld;
using UnityEngine;
using Verse;

namespace Multiplayer.Client;

// Hooks only observe data while the explicitly started 15-second capture runs.
public static class UiContextProfiler
{
    private static UiContextCapture capture;
    private static long started;
    private static int errors;
    public static void Start(long timestamp) { capture = new UiContextCapture(); started = timestamp; errors = 0; }
    public static void Clear() => capture = null;
    private static int Id(Faction faction) => faction?.loadID ?? -1;
    private static void Sample(string phase, Map map, int alert = -1)
    {
        if (!RenderProfiler.Active || !RenderProfiler.IsCaptureMainThread || capture == null || map == null) return;
        try
        {
            var counter = map.resourceCounter;
            int counterFaction = -1, designationFaction = -1;
            var mapComp = map.MpComp();
            if (mapComp?.factionData != null)
                foreach (var pair in mapComp.factionData)
                {
                    if (ReferenceEquals(pair.Value.resourceCounter, counter)) counterFaction = pair.Key;
                    if (ReferenceEquals(pair.Value.designationManager, map.designationManager)) designationFaction = pair.Key;
                }
            long units = 0, edible = 0; int nonzero = 0;
            if (counter != null)
                foreach (var pair in counter.AllCountedAmounts)
                {
                    if (pair.Value != 0) nonzero++;
                    units += pair.Value;
                    if (pair.Key?.ingestible?.HumanEdible == true) edible += pair.Value;
                }
            var building = Find.Selector?.SingleSelectedThing as Building;
            var state = new UiContextCapture.State(Id(Faction.OfPlayer), Id(Multiplayer.RealPlayerFaction), map.uniqueID,
                Id(map.ParentFaction), counter == null ? 0 : RuntimeHelpers.GetHashCode(counter), counterFaction, designationFaction,
                nonzero, units, edible, building?.thingIDNumber ?? -1, Id(building?.Faction), FactionContext.stack.Count, alert);
            capture.Sample(phase, Time.frameCount, (Stopwatch.GetTimestamp() - started) / (double)Stopwatch.Frequency, state);
        }
        catch { errors++; }
    }
    private static bool Repainting => RenderProfiler.Active && Event.current?.type == EventType.Repaint;
    public static void GuiRoot() { if (Repainting) Sample("ui-root", Find.CurrentMap); }
    public static void ResourceReadout() { if (Repainting) Sample("resource-readout", Find.CurrentMap); }
    public static void Gizmos() { if (Repainting) Sample("gizmo-grid", Find.CurrentMap); }
    public static void LowFood(AlertReport __result)
    {
        if (!RenderProfiler.Active || !RenderProfiler.IsCaptureMainThread || capture == null) return;
        var maps = Find.Maps;
        if (maps == null) return;
        for (int i = 0; i < maps.Count && i < 32; i++) Sample("low-food", maps[i], __result.active ? 1 : 0);
    }
    public static void Append(StringBuilder report)
    {
        if (capture == null) return;
        report.AppendLine("\nUI context changes (local diagnostics; resource/edible units are raw stack counts, not nutrition):");
        report.AppendLine($"Samples: {capture.Samples}; changes: {capture.Changes.Count}; dropped after cap: {capture.Dropped}; sampling errors: {errors}.");
        report.AppendLine("Seconds\tFrame\tPhase\tCurrentFaction\tRealFaction\tMap\tMapFaction\tCounterId\tCounterFaction\tDesignationFaction\tNonzeroResources\tResourceUnits\tEdibleUnits\tSelectedBuilding\tBuildingFaction\tFactionStackDepth\tLowFoodActive");
        foreach (var change in capture.Changes)
        {
            var s = change.state;
            report.AppendLine($"{change.seconds:F3}\t{change.frame}\t{change.phase}\t{s.currentFaction}\t{s.realFaction}\t{s.map}\t{s.mapFaction}\t{s.counterIdentity}\t{s.counterFaction}\t{s.designationFaction}\t{s.nonzeroResources}\t{s.resourceUnits}\t{s.edibleUnits}\t{s.selectedThing}\t{s.selectedFaction}\t{s.stackDepth}\t{s.alert}");
        }
        report.AppendLine("-1 means unavailable; counter IDs are process-local identities. Low-food is the overall alert result, repeated for sampled maps; -1 means not sampled.");
    }
}
