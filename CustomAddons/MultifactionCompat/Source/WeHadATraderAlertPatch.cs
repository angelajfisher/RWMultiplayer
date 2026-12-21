using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace MultifactionCompat
{
    // "We Had a Trader?" (Mlie.WeHadATrader) is two alerts and a setting, nothing else (no Harmony
    // patches, no saved or simulated state), so this file is its complete multifaction fix:
    //
    //  * Alert_OrbitalTrader ("Orbital trader available") scans Find.Maps for passing ships and comms
    //    consoles. Its report, label and tooltip are replaced by versions that only look at maps the
    //    local faction owns.
    //  * Alert_PawnTrader ("Trader available") reads trader pawns from PawnsFinder.AllMaps_Spawned
    //    and trader ships from Find.CurrentMap through two private getters that its label, tooltip
    //    and report all share, so those two getters are filtered instead.
    //
    // Display only: nothing here touches simulation state. Outside multiplayer the original code
    // runs unchanged. Each alert is patched through its own Harmony instance, so a signature change
    // in one rolls back only that alert.
    internal static class WeHadATraderAlertPatch
    {
        private const string Namespace = "WeHadATrader.";

        internal static void Install(string harmonyId)
        {
            InstallOne(harmonyId + ".orbitaltrader", "ORBITAL TRADER ALERT", InstallOrbital);
            InstallOne(harmonyId + ".pawntrader", "PAWN TRADER ALERT", InstallPawn);
        }

        private static void InstallOne(string id, string name, Func<Harmony, bool> install)
        {
            var harmony = new Harmony(id);
            try
            {
                if (install(harmony))
                    Log.Message($"[MP Multifaction Compat] {name} limited to the local faction's maps in multiplayer.");
            }
            catch (Exception e)
            {
                harmony.UnpatchAll(harmony.Id);
                Log.Error($"[MP Multifaction Compat] {name} PATCH FAILED (rolled back): {e}");
            }
        }

        // Faction.OfPlayer is the local faction while the interface runs.
        private static bool IsOwnMap(Map map) => map != null && map.ParentFaction == Faction.OfPlayer;

        // ---- Alert_OrbitalTrader ----

        private static Func<int, string> ticksToHumanTime;

        private static bool InstallOrbital(Harmony harmony)
        {
            var type = AccessTools.TypeByName(Namespace + "Alert_OrbitalTrader");
            if (type == null) return false;
            var report = AccessTools.DeclaredMethod(type, "GetReport");
            var label = AccessTools.DeclaredMethod(type, "GetLabel");
            var explanation = AccessTools.DeclaredMethod(type, "GetExplanation");
            // Reuse the mod's own formatter so the tooltip text cannot drift from it.
            var format = AccessTools.DeclaredMethod(type, "ticksToHumanTime");
            if (report == null || label == null || explanation == null || format == null)
                throw new InvalidOperationException("Unsupported We Had a Trader? orbital alert signature.");
            ticksToHumanTime = (Func<int, string>)Delegate.CreateDelegate(typeof(Func<int, string>), format);
            harmony.Patch(report, prefix: First(nameof(OrbitalReport)));
            harmony.Patch(label, prefix: First(nameof(OrbitalLabel)));
            harmony.Patch(explanation, prefix: First(nameof(OrbitalExplanation)));
            return true;
        }

        private static HarmonyMethod First(string method) =>
            new HarmonyMethod(typeof(WeHadATraderAlertPatch), method) { priority = Priority.First };

        internal static bool OrbitalReport(ref AlertReport __result)
        {
            if (!MP.IsInMultiplayer) return true;
            var maps = Find.Maps;
            for (var i = 0; i < maps.Count; i++)
            {
                var map = maps[i];
                if (!IsOwnMap(map) || map.passingShipManager.passingShips.Count == 0) continue;
                var console = map.listerBuildings.AllBuildingsColonistOfClass<Building_CommsConsole>().FirstOrDefault();
                if (console == null) continue;
                __result = AlertReport.CulpritIs(console);
                return false;
            }
            __result = false;
            return false;
        }

        internal static bool OrbitalLabel(ref string __result)
        {
            if (!MP.IsInMultiplayer) return true;
            var multi = false;
            var maps = Find.Maps;
            for (var i = 0; i < maps.Count && !multi; i++)
                multi = IsOwnMap(maps[i]) && maps[i].passingShipManager.passingShips.Count > 1;
            __result = (multi ? "OrbitalTraderMulti" : "OrbitalTraderSingle").Translate();
            return false;
        }

        internal static bool OrbitalExplanation(ref TaggedString __result)
        {
            if (!MP.IsInMultiplayer) return true;
            var sb = new StringBuilder();
            var maps = Find.Maps;
            for (var i = 0; i < maps.Count; i++)
            {
                if (!IsOwnMap(maps[i])) continue;
                foreach (var ship in maps[i].passingShipManager.passingShips)
                {
                    sb.AppendLine(ship.FullTitle);
                    sb.AppendLine("PawnTraderLeavesIn".Translate(ticksToHumanTime(ship.ticksUntilDeparture)));
                }
            }
            __result = string.Format("OrbitalTraderDesc".Translate().Resolve(), sb);
            return false;
        }

        // ---- Alert_PawnTrader ----

        private static bool InstallPawn(Harmony harmony)
        {
            var type = AccessTools.TypeByName(Namespace + "Alert_PawnTrader");
            if (type == null) return false;
            var pawns = AccessTools.PropertyGetter(type, "TraderPawns");
            var ships = AccessTools.PropertyGetter(type, "TraderShips");
            if (pawns == null || ships == null)
                throw new InvalidOperationException("Unsupported We Had a Trader? pawn trader alert signature.");
            harmony.Patch(pawns, postfix: new HarmonyMethod(typeof(WeHadATraderAlertPatch), nameof(PawnsPostfix)) { priority = Priority.Last });
            harmony.Patch(ships, postfix: new HarmonyMethod(typeof(WeHadATraderAlertPatch), nameof(ShipsPostfix)) { priority = Priority.Last });
            return true;
        }

        internal static void PawnsPostfix(ref IEnumerable<Pawn> __result)
        {
            if (!MP.IsInMultiplayer || __result == null) return;
            __result = __result.Where(p => IsOwnMap(p.Map));
        }

        internal static void ShipsPostfix(ref List<Building> __result)
        {
            if (!MP.IsInMultiplayer || __result == null || __result.Count == 0) return;
            __result = __result.Where(b => IsOwnMap(b.Map)).ToList();
        }
    }
}
