using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace MultifactionCompat
{
    // "We Had a Trader?" also has a plain "Trader available" alert (Alert_PawnTrader). It
    // collects trader pawns from PawnsFinder.AllMaps_Spawned (every map) and trader ships from
    // Find.CurrentMap, so it fired for traders visiting another player faction's colony. Its
    // label, tooltip and report all read the same two private getters, so filtering those to
    // maps the local faction owns scopes the whole alert. Display only: nothing here touches
    // simulation state.
    internal static class PawnTraderAlertPatch
    {
        private const string TypeName = "WeHadATrader.Alert_PawnTrader";

        internal static void Install(Harmony harmony)
        {
            var type = AccessTools.TypeByName(TypeName);
            if (type == null) return;
            var pawns = AccessTools.PropertyGetter(type, "TraderPawns");
            var ships = AccessTools.PropertyGetter(type, "TraderShips");
            if (pawns == null || ships == null)
                throw new System.InvalidOperationException("Unsupported We Had a Trader? pawn trader alert signature.");
            harmony.Patch(pawns, postfix: new HarmonyMethod(typeof(PawnTraderAlertPatch), nameof(PawnsPostfix)) { priority = Priority.Last });
            harmony.Patch(ships, postfix: new HarmonyMethod(typeof(PawnTraderAlertPatch), nameof(ShipsPostfix)) { priority = Priority.Last });
            Log.Message("[MP Multifaction Compat] \"Trader available\" alert limited to the local faction's maps in multiplayer.");
        }

        // Faction.OfPlayer is the local faction while the interface runs.
        private static bool IsOwnMap(Map map) => map != null && map.ParentFaction == Faction.OfPlayer;

        internal static void PawnsPostfix(ref IEnumerable<Pawn> __result)
        {
            if (!MP.IsInMultiplayer || __result == null) return;
            __result = __result.Where(p => IsOwnMap(p.Map));
        }

        internal static void ShipsPostfix(ref List<Building> __result)
        {
            if (!MP.IsInMultiplayer || __result == null) return;
            __result = __result.Where(b => IsOwnMap(b.Map)).ToList();
        }
    }
}
