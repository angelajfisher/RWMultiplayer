using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace GameplayNiceties
{
    // [LFS] UI Rethemed - Relationships builds its colony list (side rail, colony
    // count, who is "in the colony" in the web) from PawnsFinder's slave and prisoner
    // lists. Vanilla's IsSlaveOfColony/IsPrisonerOfColony accept any player faction,
    // so in multifaction every colony's slaves and prisoners appear. Colonists are
    // already correct because Multiplayer scopes IsColonist to the local faction.
    // This only changes what the tab lists; no simulation code reads these copies.
    internal static class RelationshipsColonyPatch
    {
        private static readonly MethodInfo Slaves = AccessTools.PropertyGetter(typeof(PawnsFinder),
            nameof(PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_SlavesOfColony));
        private static readonly MethodInfo Prisoners = AccessTools.PropertyGetter(typeof(PawnsFinder),
            nameof(PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_PrisonersOfColony));

        private static readonly List<Pawn> slaves = new();
        private static readonly List<Pawn> prisoners = new();

        internal static void Install(Harmony harmony)
        {
            var type = AccessTools.TypeByName("UIRethemed.Relationships.SocialCache");
            if (type == null) return;
            var ensure = AccessTools.DeclaredMethod(type, "Ensure");
            if (ensure == null || Slaves == null || Prisoners == null)
                throw new InvalidOperationException("Unsupported UI Rethemed - Relationships SocialCache.Ensure.");
            harmony.Patch(ensure, transpiler: new HarmonyMethod(typeof(RelationshipsColonyPatch), nameof(Transpiler)));
            Log.Message("[GameplayNiceties] UI Rethemed - Relationships limited to the local colony's slaves and prisoners in multiplayer.");
        }

        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var codes = instructions.ToList();
            Replace(codes, Slaves, nameof(LocalSlaves));
            Replace(codes, Prisoners, nameof(LocalPrisoners));
            return codes;
        }

        private static void Replace(List<CodeInstruction> codes, MethodInfo target, string replacement)
        {
            var calls = codes.Where(c => (c.opcode == OpCodes.Call || c.opcode == OpCodes.Callvirt) && Equals(c.operand, target)).ToList();
            if (calls.Count != 1)
                throw new InvalidOperationException("Expected exactly one UI Rethemed - Relationships " + target.Name + " call; found " + calls.Count);
            calls[0].opcode = OpCodes.Call;
            calls[0].operand = AccessTools.Method(typeof(RelationshipsColonyPatch), replacement);
        }

        // AddAll only iterates the list, so a reused buffer is safe.
        internal static List<Pawn> LocalSlaves() =>
            Filter(PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_SlavesOfColony, slaves, p => p.Faction);

        internal static List<Pawn> LocalPrisoners() =>
            Filter(PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_PrisonersOfColony, prisoners, p => p.HostFaction);

        private static List<Pawn> Filter(List<Pawn> all, List<Pawn> buffer, Func<Pawn, Faction> owner)
        {
            if (!MP.IsInMultiplayer) return all;
            var local = MP.RealPlayerFaction;
            buffer.Clear();
            foreach (var p in all)
                if (owner(p) == local) buffer.Add(p);
            return buffer;
        }
    }
}
