using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using Multiplayer.API;
using Multiplayer.Client.Patches;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MultifactionCompat
{
    // World Map in Motion (WorldMapLife, Workshop) runs its own caravan meetings: WMLMeet.Meet builds a
    // Dialog_NodeTreeWithFactionInfo and adds it to the window stack, on every peer, for whichever faction's caravan
    // met someone. Multiplayer's ForeignCaravanDialogs only wraps vanilla's meeting and demand incidents, so another
    // faction's meeting popped up (modal, camera thrown onto their caravan) for every player, and answering it from
    // the wrong peer desynced.
    //
    //  * Meet is wrapped in ForeignCaravanDialogs.Begin/End, so its dialog is built and tracked on every peer (each
    //    option's outcome is applied everywhere through the synced dialog click) but only added to the window stack of
    //    the player who owns the caravan, and the camera jump is skipped for everyone else.
    //  * WMLMeet.Check skips a new meeting while any meeting dialog is open, by asking the local window stack. That
    //    is simulation logic reading per-peer UI state, and once the dialog is hidden on some peers they would
    //    disagree about whether a meeting fires. The check now reads ForeignCaravanDialogs.AnyPending, which is the
    //    same on every peer.
    //
    // Presentation only otherwise: the simulation does what it did before. Outside multiplayer the original runs.
    internal static class WorldMapLifeMeetingPatch
    {
        private const string TypeName = "WorldMapLife.WMLMeet";

        internal static void Install(string harmonyId)
        {
            var meetType = AccessTools.TypeByName(TypeName);
            if (meetType == null)
                return;

            var harmony = new Harmony(harmonyId + ".worldmaplife");
            try
            {
                var meet = AccessTools.Method(meetType, "Meet");
                var check = AccessTools.Method(meetType, "Check");
                if (meet == null || check == null)
                    throw new MissingMethodException(TypeName + ".Meet/Check not found");

                harmony.Patch(meet,
                    prefix: new HarmonyMethod(typeof(WorldMapLifeMeetingPatch), nameof(MeetPrefix)) { priority = Priority.First },
                    finalizer: new HarmonyMethod(typeof(WorldMapLifeMeetingPatch), nameof(MeetFinalizer)));
                harmony.Patch(check,
                    transpiler: new HarmonyMethod(typeof(WorldMapLifeMeetingPatch), nameof(CheckTranspiler)));

                Log.Message("[MP Multifaction Compat] World Map in Motion caravan meetings shown only to the caravan's owner.");
            }
            catch (Exception e)
            {
                harmony.UnpatchAll(harmony.Id);
                Log.Error("[MP Multifaction Compat] WORLD MAP IN MOTION MEETING PATCH FAILED (rolled back): " + e);
            }
        }

        // Meet(Caravan c, ...): the dialog belongs to c's faction
        private static void MeetPrefix(Caravan c) => ForeignCaravanDialogs.Begin(c);

        private static void MeetFinalizer() => ForeignCaravanDialogs.End();

        private static IEnumerable<CodeInstruction> CheckTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var windowOfType = typeof(WindowStack).GetMethod(nameof(WindowStack.WindowOfType))
                .MakeGenericMethod(typeof(Dialog_NodeTreeWithFactionInfo));
            var shim = AccessTools.Method(typeof(WorldMapLifeMeetingPatch), nameof(PendingMeeting));

            int replaced = 0;
            foreach (var ins in instructions)
            {
                if (ins.Calls(windowOfType))
                {
                    // Find.WindowStack is already on the stack; the shim takes it as the single-player fallback
                    replaced++;
                    yield return new CodeInstruction(OpCodes.Call, shim);
                }
                else yield return ins;
            }

            if (replaced != 1)
                throw new InvalidOperationException($"expected one WindowOfType<Dialog_NodeTreeWithFactionInfo> in WMLMeet.Check, found {replaced}");
        }

        private static Dialog_NodeTreeWithFactionInfo PendingMeeting(WindowStack stack)
        {
            return MP.IsInMultiplayer
                ? ForeignCaravanDialogs.AnyPending<Dialog_NodeTreeWithFactionInfo>()
                : stack.WindowOfType<Dialog_NodeTreeWithFactionInfo>();
        }
    }
}
