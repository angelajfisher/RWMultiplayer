using System;
using HarmonyLib;
using Multiplayer.API;
using Verse;

namespace MenuMultiplayerFix
{
    internal static class GraphicRandomPatch
    {
        internal static void Install(Harmony harmony)
        {
            var getter = AccessTools.PropertyGetter(typeof(Graphic_Random), nameof(Graphic_Random.MatSingle));
            if (getter == null) throw new MissingMethodException("Graphic_Random.MatSingle");
            harmony.Patch(getter,
                prefix: new HarmonyMethod(typeof(GraphicRandomPatch), nameof(Before)) { priority = Priority.First },
                finalizer: new HarmonyMethod(typeof(GraphicRandomPatch), nameof(After)) { priority = Priority.Last });
            Log.Message("[MenuMultiplayerFix] Random graphic material selection no longer advances multiplayer simulation RNG.");
        }

        internal static void Before(out bool __state)
        {
            __state = false;
            if (!MP.IsInMultiplayer) return;
            Rand.PushState();
            __state = true;
        }

        internal static void After(ref bool __state)
        {
            if (!__state) return;
            __state = false;
            Rand.PopState();
        }
    }
}
