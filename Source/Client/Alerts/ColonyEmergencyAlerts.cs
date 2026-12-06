using System.Collections.Generic;
using HarmonyLib;
using Multiplayer.Client;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Alerts;

internal static class ColonyEmergencyAlerts
{
    internal static Faction Viewer => Multiplayer.RealPlayerFaction;
    internal static bool Applies => Multiplayer.Client != null && Multiplayer.game?.gameComp?.multifaction == true;
    internal static bool IsColony(Faction faction) => faction?.def?.isPlayer == true && faction != Multiplayer.game?.worldComp?.spectatorFaction;
    internal static bool IsMapOurs(Map map, Faction faction) => map != null && IsColony(faction) && map.ParentFaction == faction;
    internal static bool IsOurs(Pawn pawn, Faction faction) => pawn != null && IsColony(faction) &&
        (pawn.HostFaction == faction || (pawn.HostFaction == null && pawn.Faction == faction));
}

// Vanilla lists dangerously active anomalies (e.g. obelisks) from every map. Keep the viewer's own maps,
// and other maps only while the viewer has people there.
[HarmonyPatch(typeof(Alert_DangerousActivity), "HighActivity", MethodType.Getter)]
static class ColonyActivityAlert
{
    static void Postfix(List<Thing> __result)
    {
        if (!ColonyEmergencyAlerts.Applies || __result == null) return;
        var viewer = ColonyEmergencyAlerts.Viewer;
        __result.RemoveAll(t => !Concerns(t.MapHeld, viewer));
    }

    private static bool Concerns(Map map, Faction viewer)
    {
        if (map == null || !ColonyEmergencyAlerts.IsColony(viewer)) return false;
        if (ColonyEmergencyAlerts.IsMapOurs(map, viewer)) return true;

        var pawns = map.mapPawns.AllPawnsSpawned;
        for (int i = 0; i < pawns.Count; i++)
            if (pawns[i].Faction == viewer && pawns[i].HostFaction == null && pawns[i].RaceProps.Humanlike)
                return true;

        return false;
    }
}

[HarmonyPatch(typeof(Alert_FireInHomeArea), "FireInHomeArea", MethodType.Getter)]
static class ColonyFireAlert
{
    static bool Prefix(ref Fire __result)
    {
        if (!ColonyEmergencyAlerts.Applies) return true;
        __result = null;
        var viewer = ColonyEmergencyAlerts.Viewer;
        if (!ColonyEmergencyAlerts.IsColony(viewer)) return false;
        foreach (var map in Find.Maps)
        {
            if (!ColonyEmergencyAlerts.IsMapOurs(map, viewer)) continue;
            var fires = map.listerThings.ThingsOfDef(ThingDefOf.Fire);
            for (int i = 0; i < fires.Count; i++)
            {
                var fire = fires[i];
                if (map.areaManager.Home[fire.Position] && !fire.Position.Fogged(map)) { __result = (Fire)fire; return false; }
            }
        }
        return false;
    }
}

[HarmonyPatch(typeof(Alert_LifeThreateningHediff), "SickPawns", MethodType.Getter)]
static class ColonyMedicalAlert
{
    static void Postfix(List<Pawn> __result)
    {
        if (!ColonyEmergencyAlerts.Applies || __result == null) return;
        var viewer = ColonyEmergencyAlerts.Viewer;
        __result.RemoveAll(p => !ColonyEmergencyAlerts.IsOurs(p, viewer));
    }
}
