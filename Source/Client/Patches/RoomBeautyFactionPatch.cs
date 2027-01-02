using System;
using HarmonyLib;
using Multiplayer.Client.Factions;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

// BeautyUtility reads the active faction's haul manager. Room stats are shared,
// so UI queries must calculate room beauty using the same faction as map ticks.
[HarmonyPatch(typeof(RoomStatWorker_Beauty), nameof(RoomStatWorker_Beauty.GetScore))]
static class RoomBeautyFactionPatch
{
    static void Prefix(Room room, out Map __state)
    {
        __state = null;
        if (Multiplayer.Client == null || Multiplayer.game?.gameComp?.multifaction != true || room == null) return;
        var map = room.Map;
        if (map == null) return;
        var owner = map.ParentFaction;
        var faction = RoomBeautyFactionRule.Select(owner, Multiplayer.WorldComp?.spectatorFaction, owner is { IsPlayer: true });
        if (faction == null) return;
        var comp = map.MpComp();
        if (comp == null || !comp.factionData.TryGetValue(faction.loadID, out var data)) return;
        if (Faction.OfPlayer == faction && map.haulDestinationManager == data.haulDestinationManager) return;
        map.PushFaction(faction, force: true);
        __state = map;
    }

    static Exception Finalizer(Exception __exception, Map __state)
    {
        __state?.PopFaction();
        return __exception;
    }
}
