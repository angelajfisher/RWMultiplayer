using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using MP = Multiplayer.Client.Multiplayer;

namespace PerformanceOptimizerMultiplayerFix;

public static class RaidOptimization
{
    public static int Interval(JobDriver_Wait driver)
    {
        var pawn = driver?.pawn;
        if (MP.Client == null || OptimizationControls.Current?.raidWait != true ||
            JobDefOf.Wait == null || DutyDefOf.AssaultColony == null || driver.job?.def != JobDefOf.Wait || pawn?.Faction == null || pawn.Faction.def?.isPlayer != false ||
            pawn.mindState?.duty?.def != DutyDefOf.AssaultColony)
            return 4;
        return 12;
    }
    public static IEnumerable<CodeInstruction> Transpile(IEnumerable<CodeInstruction> instructions)
    {
        var codes = instructions.ToList();
        var tickCheck = AccessTools.Method(typeof(GenTicks), nameof(GenTicks.IsTickIntervalDelta), new[] { typeof(int), typeof(int), typeof(int) });
        var helper = AccessTools.Method(typeof(RaidOptimization), nameof(Interval));
        var found = new List<int>();
        for (int i = 0; i + 2 < codes.Count; i++)
            if (codes[i].opcode == OpCodes.Ldc_I4_4 && codes[i + 1].opcode == OpCodes.Ldarg_1 && codes[i + 2].Calls(tickCheck)) found.Add(i);
        if (found.Count != 1) throw new InvalidOperationException("Wait-job interval pattern changed; refusing to change combat checks.");
        int index = found[0];
        codes[index].opcode = OpCodes.Ldarg_0;
        codes.Insert(index + 1, new CodeInstruction(OpCodes.Call, helper));
        return codes;
    }
    public static void Install()
    {
        var h = new Harmony("angelajfisher.performanceoptimizer.raidwait");
        try
        {
            var action = AccessTools.DeclaredMethod(typeof(JobDriver_Wait), "<MakeNewToils>b__3_1", new[] { typeof(int) })
                ?? throw new MissingMethodException("Wait-job interval action changed");
            h.Patch(action, transpiler: new HarmonyMethod(typeof(RaidOptimization), nameof(Transpile)));
            Log.Message("[PO Multiplayer Compatibility] Assaulting raider wait interval optimization installed.");
        }
        catch (Exception e) { h.UnpatchAll(h.Id); Log.Error("[PO Multiplayer Compatibility] Raider wait optimization unavailable: " + e); }
    }
}
