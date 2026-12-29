using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Multiplayer.Client.Patches
{
    // Caravan meetings and demands run on every peer, and each option's outcome is applied everywhere through
    // NodeTreeDialogSync.SyncDialogOptionByIndex, which needs the dialog object on every peer. In multifaction the
    // dialog is only meant for the player who owns the caravan, but it used to open (modal, pausing, with the
    // camera thrown onto the caravan) for everyone. So the dialog is still built and tracked on every peer, and a
    // peer that does not own the caravan simply never adds it to its window stack.
    //
    // Everything here is local presentation only: the simulation does exactly what it did before, and the tracking
    // below is never saved, sent or read by simulation code.
    [HarmonyPatch]
    public static class ForeignCaravanDialogs
    {
        public const int NoOwner = -1;

        // Dialogs built for a caravan, newest last. Includes the visible ones so a synced click can name its dialog.
        // The game is recorded so an entry left over from a previous game (a reload builds a new Game) is ignored.
        static readonly List<(int owner, Dialog_NodeTree dialog, Game game)> tracked = new();

        // The faction that owns the caravan whose incident is executing right now, or NoOwner
        static int executingOwner = NoOwner;
        static bool hidingExecuting;

        public static bool HidingCameraMoves => hidingExecuting;

        static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(IncidentWorker_CaravanMeeting), "TryExecuteWorker");
            yield return AccessTools.DeclaredMethod(typeof(IncidentWorker_CaravanDemand), "TryExecuteWorker");
        }

        // Priority.First so the state is set before any other prefix on the method looks at it
        [HarmonyPriority(Priority.First)]
        static void Prefix(IncidentParms parms)
        {
            if (parms.target is Caravan caravan)
                Begin(caravan);
        }

        // A finalizer so an exception inside the incident cannot leave the state set
        static void Finalizer() => End();

        // For code outside the core that opens its own caravan meeting dialog (a mod's meeting). Call Begin before it
        // builds and adds the dialog and End (in a finalizer) afterwards; the dialog is then tracked for the
        // caravan's faction and only added to the window stack on the peer that owns the caravan.
        public static void Begin(Caravan caravan)
        {
            if (Multiplayer.Client == null || caravan?.Faction is not { } faction)
                return;

            executingOwner = faction.loadID;
            hidingExecuting = !IsLocalFaction(faction);
        }

        public static void End()
        {
            executingOwner = NoOwner;
            hidingExecuting = false;
        }

        // The newest tracked meeting dialog of this type that is still waiting for an answer, hidden on this peer or
        // not. Unlike WindowStack.WindowOfType it is the same on every peer, so simulation code may use it to hold
        // back a second meeting.
        public static T AnyPending<T>() where T : Dialog_NodeTree
        {
            tracked.RemoveAll(e => e.game != Current.Game);

            for (int i = tracked.Count - 1; i >= 0; i--)
                if (tracked[i].dialog is T match)
                    return match;

            return null;
        }

        // This machine's player controls the faction. Single-faction games (and no game) are always "local".
        public static bool IsLocalFaction(Faction faction)
        {
            if (Multiplayer.Client == null || Multiplayer.GameComp?.multifaction != true)
                return true;

            return faction == Multiplayer.RealPlayerFaction;
        }

        public static int OwnerOf(Dialog_NodeTree dialog)
        {
            foreach (var entry in tracked)
                if (entry.dialog == dialog)
                    return entry.owner;

            return NoOwner;
        }

        public static Dialog_NodeTree TrackedFor(int owner)
        {
            if (owner == NoOwner)
                return null;

            for (int i = tracked.Count - 1; i >= 0; i--)
                if (tracked[i].owner == owner)
                    return tracked[i].dialog;

            return null;
        }

        public static void Forget(Dialog_NodeTree dialog) => tracked.RemoveAll(e => e.dialog == dialog);

        [HarmonyPatch(typeof(WindowStack), nameof(WindowStack.Add))]
        static class AddPatch
        {
            [HarmonyPriority(Priority.First)]
            static bool Prefix(Window window)
            {
                if (executingOwner == NoOwner || window is not Dialog_NodeTree dialog)
                    return true;

                // One live dialog per owner: a newer one replaces whatever that faction had left over
                tracked.RemoveAll(e => e.owner == executingOwner);
                tracked.Add((executingOwner, dialog, Current.Game));

                return !hidingExecuting;
            }
        }
    }

    // Another faction's caravan meeting must not move this player's camera or selection either
    [HarmonyPatch]
    static class NoCameraJumpingForForeignCaravanDialogs
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(CameraJumper), nameof(CameraJumper.TrySelect));
            yield return AccessTools.Method(typeof(CameraJumper), nameof(CameraJumper.TryJumpAndSelect));
            yield return AccessTools.Method(typeof(CameraJumper), nameof(CameraJumper.TryJump), new[] { typeof(GlobalTargetInfo), typeof(CameraJumper.MovementMode) });
        }

        static bool Prefix() => !ForeignCaravanDialogs.HidingCameraMoves;
    }
}
