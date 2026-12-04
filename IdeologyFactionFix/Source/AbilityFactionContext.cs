using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using Verse;
using HarmonyLib;
using Multiplayer.Client;
using RimWorld;

namespace IdeologyFactionFix;

[HarmonyPatch(typeof(Pawn_AbilityTracker), nameof(Pawn_AbilityTracker.AllAbilitiesForReading), MethodType.Getter)]
static class AbilityFactionContext
{
    public static bool ActiveForFaction(Precept_Role role)
    {
        if (!ColonyScope.Enabled || role is not Precept_RoleSingle single || IdeologyColonyData.Current == null) return role.Active;
        var faction = Faction.OfPlayer;
        return ColonyScope.IsColony(faction) && (IdeologyColonyData.Current.Read(single,faction,true).active || DebugSettings.activateAllIdeoRoles);
    }
    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var target=AccessTools.PropertyGetter(typeof(Precept_Role),nameof(Precept_Role.Active));
        var replacement=AccessTools.Method(typeof(AbilityFactionContext),nameof(ActiveForFaction));
        int found=0;
        foreach(var instruction in instructions)
        {
            if (instruction.Calls(target)) { instruction.opcode=OpCodes.Call; instruction.operand=replacement; found++; }
            yield return instruction;
        }
        if(found!=1) throw new InvalidOperationException("Expected exactly one role activity check in the ability tracker, found "+found);
    }
    static void Prefix(Pawn_AbilityTracker __instance, out bool __state)
    {
        __state = false;
        var faction = ColonyScope.ForPawn(__instance.pawn);
        if (!ColonyScope.Enabled || faction == null || faction == Faction.OfPlayer) return;
        FactionContext.Push(faction);
        __state = true;
    }
    static Exception Finalizer(Exception __exception, bool __state)
    {
        if (__state) FactionContext.Pop();
        return __exception;
    }
}
