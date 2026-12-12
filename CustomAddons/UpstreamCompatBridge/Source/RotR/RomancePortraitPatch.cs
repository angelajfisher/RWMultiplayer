using System;
using HarmonyLib;
using Multiplayer.API;
using UnityEngine;
using Verse;

namespace UpstreamCompatBridge.RotR
{
    internal static class RomancePortraitPatch
    {
        internal static void Install(Harmony harmony)
        {
            var type = AccessTools.TypeByName("RomanceOnTheRim.MoteLover");
            if (type == null)
            {
                Log.Message("[Upstream Compat Bridge] Romance on the Rim absent; portrait patch inactive.");
                return;
            }
            var method = AccessTools.DeclaredMethod(type, "SetupMote", new[] { typeof(Pawn), typeof(Color?) });
            if (method == null || method.ReturnType != typeof(void) || method.IsStatic)
                throw new InvalidOperationException("Unsupported Romance on the Rim lover portrait signature.");
            harmony.Patch(method,
                prefix: new HarmonyMethod(typeof(RomancePortraitPatch), nameof(Prefix)) { priority = Priority.First },
                finalizer: new HarmonyMethod(typeof(RomancePortraitPatch), nameof(Finalizer)) { priority = Priority.Last });
            Log.Message("[Upstream Compat Bridge] Lover portrait rendering isolated from multiplayer simulation RNG.");
        }

        // SetupMote only prepares cosmetic portrait/material state. Keep mote
        // creation and spawning outside this scope: their normal RNG is unchanged.
        internal static void Prefix(out bool __state)
        {
            __state = false;
            if (!MP.IsInMultiplayer) return;
            Rand.PushState();
            __state = true;
        }

        // A finalizer restores state on success AND exceptions. A void finalizer
        // leaves the original exception intact; clear state before popping so a
        // repeated finalization cannot pop an outer scope.
        internal static void Finalizer(ref bool __state)
        {
            if (!__state) return;
            __state = false;
            Rand.PopState();
        }
    }
}
