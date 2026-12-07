using HarmonyLib;
using Multiplayer.Common;
using Multiplayer.Common.Networking.Packet;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace Multiplayer.Client;

// Tracks local pause feedback and whether the scheduled command has been applied.
public static class LocalPauseFeedback
{
    private static readonly PauseFeedbackTracker tracker = new();
    private static MultiplayerSession owner;
    private static int barrierId;
    private static bool barrierWarning;
    private static float barrierShownAt;
    private static string barrierWaiting = "";
    public static bool CatchingUpToPause => barrierId != 0 && tracker.IsCatchingUpToBarrier(barrierId);
    private static void RefreshSession()
    {
        if (ReferenceEquals(owner, Multiplayer.session)) return;
        Reset(); owner = Multiplayer.session;
    }
    // A rejoin keeps the session but discards queued commands, which would otherwise stay pending forever.
    public static void Reset()
    {
        tracker.Clear(); barrierId = 0; barrierWarning = false; barrierWaiting = ""; barrierShownAt = 0;
    }
    public static void Requested(int target)
    {
        if (Multiplayer.session == null || Multiplayer.IsReplay) return;
        RefreshSession(); tracker.Request(target, Time.realtimeSinceStartup);
    }
    public static void Received(ScheduledCommand cmd)
    {
        if (Multiplayer.session == null || Multiplayer.IsReplay || Current.ProgramState != ProgramState.Playing) return;
        RefreshSession(); tracker.Received(cmd, Multiplayer.session.playerId, Time.realtimeSinceStartup);
    }
    public static void Applied(ScheduledCommand cmd)
    {
        if (Multiplayer.session == null || Multiplayer.IsReplay) return;
        RefreshSession(); tracker.Applied(cmd);
        if (cmd.pauseBarrierId != 0)
        {
            Multiplayer.Client.Send(new ClientPauseBarrierPacket(cmd.pauseBarrierId, false));
        }
    }
    public static void BarrierState(ServerPauseBarrierPacket packet)
    {
        RefreshSession();
        if (barrierId != packet.id) barrierShownAt = Time.realtimeSinceStartup;
        barrierId = packet.id; barrierWarning = packet.warning; barrierWaiting = packet.waiting ?? "";
    }
    [HarmonyPatch(typeof(UIRoot_Play), nameof(UIRoot_Play.UIRootOnGUI))]
    private static class DrawPending
    {
        private static void Postfix()
        {
            if (Multiplayer.Client == null || Multiplayer.game?.gameComp == null || Multiplayer.IsReplay) return;
            RefreshSession();
            foreach (int id in tracker.DiscardPassed(TickPatch.Timer))
                Multiplayer.Client.Send(new ClientPauseBarrierPacket(id, false));
            int target = WorldRendererUtility.WorldSelected ? ScheduledCommand.Global : Find.CurrentMap?.uniqueID ?? ScheduledCommand.Global;
            var status = tracker.ForView(target, Multiplayer.game.gameComp.asyncTime, Time.realtimeSinceStartup);
            bool showBarrier = barrierId != 0 && (barrierWarning || Time.realtimeSinceStartup - barrierShownAt >= 0.5f);
            if (status == PauseFeedbackTracker.Status.None && !showBarrier) return;
            bool catchingUp = showBarrier && tracker.IsCatchingUpToBarrier(barrierId);
            string message = catchingUp ? "MpPauseBarrierCatchingUp".Translate() : showBarrier ? "MpPauseBarrierWaiting".Translate(barrierWaiting) : status == PauseFeedbackTracker.Status.Requested ? "MpPauseRequestSending".Translate() : "MpPauseRequestReceived".Translate();
            var rect = new Rect(Mathf.Max(0, UI.screenWidth - 510), Mathf.Max(0, UI.screenHeight - 145), 495, 36);
            Widgets.DrawBoxSolid(rect, new Color(0f, 0f, 0f, 0.82f));
            var oldAnchor = Text.Anchor; var oldFont = Text.Font; var oldColor = GUI.color;
            Text.Anchor = TextAnchor.MiddleCenter; Text.Font = GameFont.Small; GUI.color = Color.white;
            Widgets.Label(rect, message);
            if (barrierId != 0 && barrierWarning && Multiplayer.LocalServer != null && Widgets.ButtonText(new Rect(rect.x, rect.y - 36, rect.width, 32), "MpPauseBarrierRelease".Translate()))
                Multiplayer.Client.Send(new ClientPauseBarrierPacket(barrierId, true));
            GUI.color = oldColor; Text.Font = oldFont; Text.Anchor = oldAnchor;
        }
    }
}
