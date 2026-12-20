using System.Collections.Generic;
using System.Linq;
using System.Text;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace MultifactionCompat
{
    // "We Had a Trader?" scans every map for passing ships and comms consoles, so
    // the "Orbital trader available" alert also fired for ships visiting another
    // player faction's colony. Restrict its report, label and tooltip to maps the
    // local faction owns. Display only: nothing here touches simulation state.
    internal static class OrbitalTraderAlertPatch
    {
        private const string TypeName = "WeHadATrader.Alert_OrbitalTrader";

        internal static void Install(Harmony harmony)
        {
            var type = AccessTools.TypeByName(TypeName);
            if (type == null) return;
            var report = AccessTools.DeclaredMethod(type, "GetReport");
            var label = AccessTools.DeclaredMethod(type, "GetLabel");
            var explanation = AccessTools.DeclaredMethod(type, "GetExplanation");
            if (report == null || label == null || explanation == null)
                throw new System.InvalidOperationException("Unsupported We Had a Trader? alert signature.");
            harmony.Patch(report, prefix: new HarmonyMethod(typeof(OrbitalTraderAlertPatch), nameof(ReportPrefix)) { priority = Priority.First });
            harmony.Patch(label, prefix: new HarmonyMethod(typeof(OrbitalTraderAlertPatch), nameof(LabelPrefix)) { priority = Priority.First });
            harmony.Patch(explanation, prefix: new HarmonyMethod(typeof(OrbitalTraderAlertPatch), nameof(ExplanationPrefix)) { priority = Priority.First });
            Log.Message("[MP Multifaction Compat] \"Orbital trader available\" alert limited to the local faction's maps in multiplayer.");
        }

        // Faction.OfPlayer is the local faction while the interface runs.
        private static IEnumerable<Map> OwnMaps() =>
            Find.Maps.Where(m => m.ParentFaction == Faction.OfPlayer);

        internal static bool ReportPrefix(ref AlertReport __result)
        {
            if (!MP.IsInMultiplayer) return true;
            foreach (var map in OwnMaps())
            {
                if (map.passingShipManager.passingShips.Count == 0) continue;
                var console = map.listerBuildings.AllBuildingsColonistOfClass<Building_CommsConsole>().FirstOrDefault();
                if (console != null)
                {
                    __result = AlertReport.CulpritIs(console);
                    return false;
                }
            }
            __result = false;
            return false;
        }

        internal static bool LabelPrefix(ref string __result)
        {
            if (!MP.IsInMultiplayer) return true;
            __result = OwnMaps().Any(m => m.passingShipManager.passingShips.Count > 1)
                ? "OrbitalTraderMulti".Translate()
                : "OrbitalTraderSingle".Translate();
            return false;
        }

        internal static bool ExplanationPrefix(ref TaggedString __result)
        {
            if (!MP.IsInMultiplayer) return true;
            var sb = new StringBuilder();
            foreach (var map in OwnMaps())
                foreach (var ship in map.passingShipManager.passingShips)
                {
                    sb.AppendLine(ship.FullTitle);
                    sb.AppendLine("PawnTraderLeavesIn".Translate(HoursText(ship.ticksUntilDeparture)));
                }
            __result = string.Format("OrbitalTraderDesc".Translate().Resolve(), sb);
            return false;
        }

        private static string HoursText(int ticks)
        {
            if (ticks < 2500) return "LessThanAnHour".Translate();
            var hours = (int)System.Math.Ceiling(ticks / 2500.0);
            return hours == 1 ? "AboutAnHour".Translate() : "AmountOfHours".Translate(hours.ToString());
        }
    }
}
