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
            if (AccessTools.TypeByName(Layers[0]) == null)
            {
                Log.Message("[Desynctegrator] Visual Tweaks absent; effect RNG patch inactive.");
                return;
            }
            foreach (var name in Layers)
            {
                var method = AccessTools.DeclaredMethod(AccessTools.TypeByName(name), "Spawn");
                if (method == null)
                    throw new InvalidOperationException("Unsupported Visual Tweaks effect signature: " + name);
                harmony.Patch(method,
                    prefix: new HarmonyMethod(typeof(VisualEffectsRngPatch), nameof(Prefix)) { priority = Priority.First },
                    finalizer: new HarmonyMethod(typeof(VisualEffectsRngPatch), nameof(Finalizer)) { priority = Priority.Last });
            }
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
