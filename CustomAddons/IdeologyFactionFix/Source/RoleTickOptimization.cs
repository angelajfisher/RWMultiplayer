using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using Multiplayer.Client.AsyncTime;
using RimWorld;
using Verse;

namespace IdeologyFactionFix;

// Preserve Precept_Role.Tick and all explicit refreshes. Only its automatic
// world-tick refresh is staggered; no local UI clock or unsaved cache is used.
public static class RoleTickOptimization
{
    private const int Interval = 60;
    public static void Refresh(Precept_Role role)
    {
        if (!ColonyScope.Enabled || !AsyncWorldTimeComp.tickingWorld || Find.TickManager == null)
        {
            role.RecacheActivity();
            return;
        }
        int slot = ((role.ID % Interval) + Interval) % Interval;
        if (Find.TickManager.TicksGame % Interval == slot) role.RecacheActivity();
    }

    public static IEnumerable<CodeInstruction> Transpile(IEnumerable<CodeInstruction> instructions)
    {
        var codes = instructions.ToList();
        var original = AccessTools.Method(typeof(Precept_Role), nameof(Precept_Role.RecacheActivity));
        var replacement = AccessTools.Method(typeof(RoleTickOptimization), nameof(Refresh));
        int matches = 0;
        foreach (var code in codes)
            if (code.Calls(original)) { code.opcode = OpCodes.Call; code.operand = replacement; matches++; }
        if (matches != 1) throw new InvalidOperationException("Role tick refresh call changed; preserving the original behavior.");
        return codes;
    }

    public static void Install()
    {
        var harmony = new Harmony("angelajfisher.ideologyfactionfix.roletick");
        try
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Precept_Role), nameof(Precept_Role.Tick)),
                transpiler: new HarmonyMethod(typeof(RoleTickOptimization), nameof(Transpile)));
            Log.Message("[MP Ideology Faction Fix] Staggered world-tick role refresh installed.");
        }
        catch (Exception e)
        {
            harmony.UnpatchAll(harmony.Id);
            Log.Warning("[MP Ideology Faction Fix] Role tick optimization unavailable: " + e.Message);
        }
    }
}
