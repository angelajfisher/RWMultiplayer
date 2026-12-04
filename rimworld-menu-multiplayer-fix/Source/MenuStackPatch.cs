using System;
using HarmonyLib;
using Multiplayer.API;
using Verse;

namespace MenuMultiplayerFix
{
    public static class MenuStackPatch
    {
        public static void Install(Harmony harmony)
        {
            Type type = AccessTools.TypeByName("WhatsTodaysMenu.CompTodaysMenu");
            var target = type == null ? null : AccessTools.DeclaredMethod(type, "AllowStackWith", new[] { typeof(Thing) });
            if (target == null || target.ReturnType != typeof(bool))
                throw new InvalidOperationException("Expected What's Today's Menu AllowStackWith(Thing) method was not found.");
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(MenuStackPatch), nameof(Prefix)) { priority = Priority.First });
        }
        public static bool Prefix(ref bool __result)
        {
            if (!MP.IsInMultiplayer) return true;
            // Only this presentation-dependent component is bypassed. The outer
            // ThingWithComps.CanStackWith loop still checks all other components.
            __result = true;
            return false;
        }
    }
}
