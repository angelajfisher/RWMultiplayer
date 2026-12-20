using HarmonyLib;
using Multiplayer.API;
using Verse;

namespace Desynctegrator
{
    // Bubble creation depends on each player's camera and mote settings.
    internal static class IdleThinkingBubblePatch
    {
        internal static void Install(Harmony harmony)
        {
            var type = AccessTools.TypeByName("DSFI.Jobs.IdleJobDriver_Thinking");
            if (type == null) return;
            var method = AccessTools.DeclaredMethod(type, "MakeThinkingBubble", new[] { typeof(Pawn), typeof(Pawn) });
            if (method == null)
            {
                Log.Error("[Desynctegrator] IDLE THINKING BUBBLE PATCH FAILED: MakeThinkingBubble not found.");
                return;
            }
            harmony.Patch(method,
                prefix: new HarmonyMethod(typeof(IdleThinkingBubblePatch), nameof(Prefix)) { priority = Priority.First },
                finalizer: new HarmonyMethod(typeof(IdleThinkingBubblePatch), nameof(Finalizer)) { priority = Priority.Last });
            Log.Message("[Desynctegrator] Do Something for Idle thinking bubble RNG isolated.");
        }

        private static void Prefix(out bool __state)
        {
            __state = false;
            if (!MP.IsInMultiplayer) return;
            Rand.PushState();
            __state = true;
        }

        private static void Finalizer(ref bool __state)
        {
            if (!__state) return;
            __state = false;
            Rand.PopState();
        }
    }
}
