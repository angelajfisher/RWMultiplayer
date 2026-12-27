#if RW17
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

// Multifaction: a pawn from one player faction standing on another's map (an arrested colonist, a
// visitor) is rejected by vanilla's "pawn.Faction.IsPlayer and the chair is another faction's" check in
// Toils_Ingest, so it eats standing. Treat it like a guest of the chair's faction. See ChairFactionRule.
[HarmonyPatch]
static class ChairFactionPatch
{
    const string ValidatorName = "<TryFindChairOrSpot>g__BaseChairValidator|";

    static readonly MethodInfo IsPlayerGetter = AccessTools.PropertyGetter(typeof(Faction), nameof(Faction.IsPlayer));
    static readonly MethodInfo Replacement = AccessTools.Method(typeof(ChairFactionPatch), nameof(IsPlayerAndBlocks));

    static MethodBase TargetMethod() =>
        typeof(Toils_Ingest).GetNestedTypes(BindingFlags.NonPublic)
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
            .SingleOrDefault(m => m.Name.StartsWith(ValidatorName));

    // Stack at the original call: [pawn.Faction]. Replace Faction.IsPlayer with
    // IsPlayerAndBlocks(pawn.Faction, t, pawn), where t is the validator's argument and pawn the closure field.
    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
    {
        var pawnField = original.DeclaringType.GetField("pawn", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Chair validator closure has no pawn field.");

        var list = instructions.ToList();
        int count = 0;
        for (int i = 0; i < list.Count; i++)
        {
            if (!list[i].Calls(IsPlayerGetter)) continue;

            var first = new CodeInstruction(OpCodes.Ldarg_1);
            first.labels.AddRange(list[i].labels);
            list[i].labels.Clear();
            list.RemoveAt(i);
            list.InsertRange(i, new[]
            {
                first,
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldfld, pawnField),
                new CodeInstruction(OpCodes.Call, Replacement),
            });
            i += 3;
            count++;
        }
        if (count != 1)
            throw new InvalidOperationException($"Expected one Faction.IsPlayer call in the chair validator, found {count}.");
        return list;
    }

    static bool IsPlayerAndBlocks(Faction pawnFaction, Thing chair, Pawn pawn) =>
        ChairFactionRule.BlocksChair(pawnFaction.IsPlayer, chair.Faction is { IsPlayer: true });
}
#endif
