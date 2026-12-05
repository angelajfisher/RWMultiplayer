using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace IdeologyFactionFix;

// Multiplayer's ritual proxy can reuse the static list from a different dialog.
// Borrow it only while drawing; do not mutate ritual assignments or sync state.
[HarmonyPatch(typeof(Dialog_BeginRitual), "DrawRoleSelection")]
static class RitualRoleSelection
{
    static readonly AccessTools.FieldRef<Dialog_BeginRitual, Precept_Ritual> ritualField = AccessTools.FieldRefAccess<Dialog_BeginRitual, Precept_Ritual>("ritual");
    static readonly System.Reflection.FieldInfo rolesField = AccessTools.Field(typeof(Dialog_BeginRitual), "cachedRoles");
    static List<Precept_Role> ForRitual(Precept_Ritual ritual, Faction faction)
    {
        var result = new List<Precept_Role>();
        if (ritual?.ideo == null || !ColonyScope.IsColony(faction)) return result;
        foreach (var role in ritual.ideo.RolesListForReading)
            if (!role.def.leaderRole) result.Add(role);
        var leader = faction.ideos?.PrimaryIdeo?.RolesListForReading.FirstOrDefault(r => r.def.leaderRole);
        if (leader != null) result.Add(leader);
        result.Sort((a,b) => a.def.displayOrderInImpact.CompareTo(b.def.displayOrderInImpact));
        return result;
    }
    static void Prefix(Dialog_BeginRitual __instance, Pawn pawn, out List<Precept_Role> __state)
    {
        __state = null;
        if (!ColonyScope.Enabled) return;
        var faction = ColonyScope.ForPawn(pawn) ?? Faction.OfPlayer;
        var ritual = ritualField(__instance);
        if (ritual?.ideo == null || !ColonyScope.IsColony(faction)) return;
        __state = (List<Precept_Role>)rolesField.GetValue(null);
        rolesField.SetValue(null, ForRitual(ritual, faction));
    }
    static Exception Finalizer(Exception __exception, List<Precept_Role> __state)
    {
        if (__state != null) rolesField.SetValue(null, __state);
        return __exception;
    }
}
