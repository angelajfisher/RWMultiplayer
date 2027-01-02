using System;
using System.Linq;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace MultifactionCompat
{
    // Dubs Bad Hygiene's toilets, latrines, basins, showers and baths (Building_AssignableFixture) and its
    // stall doors (Building_StallDoor, not a vanilla Building_Door) carry CompForbiddable. Multiplayer keeps forbid state per faction, and a building is only "unforbidden"
    // for the faction that built it. A colonist of another player faction who is visiting that map
    // therefore sees every fixture as forbidden, cannot toggle it (it is not their building), and has to
    // build their own.
    //
    // For such a visitor the fixture follows its owner's setting instead: usable while the owner allows
    // it, off limits when the owner forbids it. Only fixtures owned by a *player* faction and asked about
    // on behalf of a different *player* faction are affected, so NPC-owned fixtures, ownerless ones and a
    // faction's own pawns behave as before. The answer depends only on shared simulation data (owner and
    // asking faction), so every peer computes the same result.
    internal static class DubsHygieneVisitorFixturePatch
    {
        private static Type[] followedTypes;

        internal static void Install(string harmonyId)
        {
            var harmony = new Harmony(harmonyId + ".dubshygienevisitors");
            try
            {
                followedTypes = new[] { "DubsBadHygiene.Building_AssignableFixture", "DubsBadHygiene.Building_StallDoor" }
                    .Select(AccessTools.TypeByName).Where(t => t != null).ToArray();
                if (followedTypes.Length == 0) return;
                var target = AccessTools.DeclaredMethod(typeof(ForbidUtility), nameof(ForbidUtility.IsForbidden),
                    new[] { typeof(Thing), typeof(Faction) });
                if (target == null || target.ReturnType != typeof(bool))
                    throw new InvalidOperationException("Unsupported ForbidUtility.IsForbidden(Thing, Faction) signature.");
                harmony.Patch(target, postfix: new HarmonyMethod(typeof(DubsHygieneVisitorFixturePatch), nameof(Postfix)) { priority = Priority.Last });
                Log.Message("[MP Multifaction Compat] Dubs Bad Hygiene fixtures and stall doors follow their owner's forbid setting for visiting player factions.");
            }
            catch (Exception e)
            {
                harmony.UnpatchAll(harmony.Id);
                Log.Error("[MP Multifaction Compat] DUBS HYGIENE VISITOR PATCH FAILED (rolled back): " + e);
            }
        }

        private static bool IsFollowed(Thing t)
        {
            foreach (var type in followedTypes)
                if (type.IsInstanceOfType(t)) return true;
            return false;
        }

        private static void Postfix(Thing t, Faction faction, ref bool __result)
        {
            if (!__result || !MP.IsInMultiplayer || faction == null || t == null || !faction.IsPlayer) return;
            if (!IsFollowed(t)) return;
            var owner = t.Faction;
            if (owner == null || owner == faction || !owner.IsPlayer) return;
            __result = ForbidUtility.IsForbidden(t, owner); // owner != faction, so this cannot recurse
        }
    }
}
