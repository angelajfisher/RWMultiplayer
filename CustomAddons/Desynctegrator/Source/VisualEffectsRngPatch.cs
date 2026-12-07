using System;
using HarmonyLib;
using Multiplayer.API;
using Verse;

namespace Desynctegrator
{
    // Visual Tweaks spawns cosmetic effects from simulation code (explosions and
    // damage) and rolls them on the shared RNG. Whether an effect spawns depends
    // on that player's settings, shader support and screenshot mode, so peers
    // draw different counts. Isolate the rolls; the effects themselves still show.
    internal static class VisualEffectsRngPatch
    {
        private static readonly string[] Layers =
        {
            "VisualTweaks.BuildingImpactLayer", "VisualTweaks.ExplosionRippleLayer",
            "VisualTweaks.ShieldRippleLayer", "VisualTweaks.MechSparkLayer"
        };

        internal static void Install(Harmony harmony)
        {
            if (AccessTools.TypeByName("VisualTweaks.OverlayMapComponent") == null)
            {
                Log.Message("[Desynctegrator] Visual Tweaks absent; effect RNG patch inactive.");
                return;
            }
            // Each layer stands alone: one renamed effect must not unprotect the rest.
            int patched = 0;
            foreach (var name in Layers)
            {
                var type = AccessTools.TypeByName(name);
                var method = type == null ? null : AccessTools.DeclaredMethod(type, "Spawn");
                if (method == null)
                {
                    Log.Error("[Desynctegrator] VISUAL EFFECT RNG PATCH FAILED: unsupported " + name + "; it can still desync.");
                    continue;
                }
                harmony.Patch(method,
                    prefix: new HarmonyMethod(typeof(VisualEffectsRngPatch), nameof(Prefix)) { priority = Priority.First },
                    finalizer: new HarmonyMethod(typeof(VisualEffectsRngPatch), nameof(Finalizer)) { priority = Priority.Last });
                patched++;
            }
            if (patched == Layers.Length)
                Log.Message("[Desynctegrator] Visual Tweaks impact, ripple and spark effects isolated from multiplayer simulation RNG.");
        }

        internal static void Prefix(out bool __state)
        {
            __state = false;
            if (!MP.IsInMultiplayer) return;
            Rand.PushState();
            __state = true;
        }

        internal static void Finalizer(ref bool __state)
        {
            if (!__state) return;
            __state = false;
            Rand.PopState();
        }
    }
}
