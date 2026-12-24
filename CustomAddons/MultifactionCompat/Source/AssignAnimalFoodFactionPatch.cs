using System;
using System.Collections.Generic;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace MultifactionCompat
{
    // Assign Animal Food (nercury.AssignAnimalFood) stores a caravan and a tamer food-policy *id* on
    // each pawn and looks it up in Current.Game.foodRestrictionDatabase. With several player factions
    // Multiplayer swaps that database for the running faction's, and starting policies reuse ids across
    // factions, so a lookup only means something in the owning pawn's faction database. World ticks
    // (caravan travel) run in the spectator faction's context, where the lookup misses; the mod then
    // permanently overwrites the pawn's setting with "unset" (-2).
    //
    // While one of the mod's three resolvers runs for a pawn, its private LookupPolicy reads the pawn's
    // own faction's database instead. Reads only; outside multiplayer, or when the active database
    // already is the pawn's, the original code runs unchanged. Not covered: the mod's colony-wide
    // "Animal" default policy (ResolveColonySeed) is one id for the whole game and its getter can create
    // a policy, so it is left alone rather than pointed at another faction's database.
    internal static class AssignAnimalFoodFactionPatch
    {
        [ThreadStatic] private static Pawn resolving;
        [ThreadStatic] private static int depth;

        internal static void Install(string harmonyId)
        {
            var harmony = new Harmony(harmonyId + ".assignanimalfood");
            try
            {
                var resolver = AccessTools.TypeByName("AssignAnimalFood.PolicyResolver");
                if (resolver == null) return;
                var lookup = AccessTools.DeclaredMethod(resolver, "LookupPolicy");
                var entries = new[]
                {
                    AccessTools.DeclaredMethod(resolver, "ResolveCaravan"),
                    AccessTools.DeclaredMethod(resolver, "ResolveTamer"),
                    AccessTools.DeclaredMethod(resolver, "ResolveDefaultForSlot"),
                };
                if (lookup == null || Array.IndexOf(entries, null) >= 0)
                    throw new InvalidOperationException("Unsupported Assign Animal Food PolicyResolver signature.");

                foreach (var entry in entries)
                    harmony.Patch(entry,
                        prefix: new HarmonyMethod(typeof(AssignAnimalFoodFactionPatch), nameof(Enter)) { priority = Priority.First },
                        finalizer: new HarmonyMethod(typeof(AssignAnimalFoodFactionPatch), nameof(Leave)) { priority = Priority.Last });
                harmony.Patch(lookup, prefix: new HarmonyMethod(typeof(AssignAnimalFoodFactionPatch), nameof(LookupPrefix)) { priority = Priority.First });
                Log.Message("[MP Multifaction Compat] Assign Animal Food policy lookups use the pawn's own faction in multiplayer.");
            }
            catch (Exception e)
            {
                harmony.UnpatchAll(harmony.Id);
                Log.Error("[MP Multifaction Compat] ASSIGN ANIMAL FOOD PATCH FAILED (rolled back): " + e);
            }
        }

        // The first argument of all three resolvers is the pawn.
        private static void Enter(Pawn __0)
        {
            if (depth++ == 0) resolving = __0;
        }

        private static void Leave()
        {
            if (depth > 0 && --depth == 0) resolving = null;
        }

        // The pawn's own faction database, or null when the active one is already right (or unknown).
        private static FoodRestrictionDatabase OwnDatabase()
        {
            var pawn = resolving;
            if (pawn == null || !MP.IsInMultiplayer) return null;
            var faction = pawn.Faction ?? pawn.HostFaction;
            var data = Multiplayer.Client.Multiplayer.game?.worldComp?.factionData;
            if (faction == null || data == null || !data.TryGetValue(faction.loadID, out var own)) return null;
            var db = own.foodRestrictionDatabase;
            return db == null || db == Current.Game.foodRestrictionDatabase ? null : db;
        }

        private static bool LookupPrefix(int id, ref FoodPolicy __result)
        {
            var db = OwnDatabase();
            if (db == null) return true;
            List<FoodPolicy> all = db.AllFoodRestrictions;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].id != id) continue;
                __result = all[i];
                return false;
            }
            __result = null;
            return false;
        }
    }
}
