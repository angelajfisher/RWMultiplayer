using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Factions;

// Between ticks and commands, every map should expose the local player faction's managers, since that is
// what the UI draws and edits. Simulation code sets its own faction before running, so restoring them
// here only affects what this player sees. A mismatch means something switched factions without restoring,
// which shows up as the home area, allowed areas or zones apparently disappearing.
static class LocalFactionMapData
{
    private static readonly HashSet<string> reported = new();

    public static void Ensure(Map map)
    {
        if (!Multiplayer.InInterface || Multiplayer.GameComp?.multifaction != true) return;

        var faction = Multiplayer.RealPlayerFaction;
        var comp = map?.MpComp();
        if (faction == null || comp == null || !comp.factionData.TryGetValue(faction.loadID, out var data)) return;

        if (map.areaManager == data.areaManager &&
            map.zoneManager == data.zoneManager &&
            map.designationManager == data.designationManager &&
            map.planManager == data.planManager)
            return;

        var found = $"areas={Owner(comp, d => d.areaManager == map.areaManager)}, " +
                    $"zones={Owner(comp, d => d.zoneManager == map.zoneManager)}, " +
                    $"designations={Owner(comp, d => d.designationManager == map.designationManager)}, " +
                    $"plans={Owner(comp, d => d.planManager == map.planManager)}";

        // Once per distinct state, this runs every frame
        if (reported.Add($"{map.uniqueID} {faction.loadID} {found}"))
            Log.Warning($"[Faction map data] Map {map.uniqueID} showed another faction's data to faction {faction.loadID}, " +
                        $"restoring. Found {found}; Faction.OfPlayer={Faction.OfPlayer?.loadID}, timer={TickPatch.Timer}, " +
                        $"FactionContext depth={FactionContext.stack.Count}. Last switch: faction {comp.lastSetFactionId} " +
                        $"during {comp.lastSetContext} at timer {comp.lastSetTimer}. " +
                        $"Last interface-time switch to another faction:\n{comp.lastNonLocalInterfaceSet ?? "(none)"}");

        comp.SetFaction(faction);
    }

    private static string Owner(MultiplayerMapComp comp, System.Predicate<FactionMapData> matches)
    {
        foreach (var kv in comp.factionData)
            if (matches(kv.Value))
                return kv.Key.ToString();

        return "unknown";
    }
}

[HarmonyPatch(typeof(Map), nameof(Map.MapUpdate))]
static class LocalFactionMapDataOnUpdate
{
    static void Prefix(Map __instance) => LocalFactionMapData.Ensure(__instance);
}

[HarmonyPatch(typeof(UIRoot_Play), nameof(UIRoot_Play.UIRootOnGUI))]
static class LocalFactionMapDataOnGUI
{
    static void Prefix() => LocalFactionMapData.Ensure(Find.CurrentMap);
}
