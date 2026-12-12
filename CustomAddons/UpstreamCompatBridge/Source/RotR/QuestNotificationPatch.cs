using System;
using HarmonyLib;
using Multiplayer.API;
using Verse;

namespace UpstreamCompatBridge.RotR
{
    // QuestUtils.SendNotification opens a modal "Outcome" dialog from quest simulation code, so
    // every player got a popup for every other colony's orphan/adoption/trade outcome. The dialog
    // is still created on every peer (see RotRDialogVisibility); only this machine's display of it
    // is dropped when the quest ran for another colony. Presentation only: no simulation state.
    internal static class QuestNotificationPatch
    {
        internal static void Install(Harmony harmony)
        {
            var type = AccessTools.TypeByName("RomanceOnTheRim.QuestUtils");
            if (type == null) return;
            var method = AccessTools.DeclaredMethod(type, "SendNotification", new[] { typeof(string), typeof(string), typeof(string) });
            if (method == null || method.ReturnType != typeof(void))
                throw new InvalidOperationException("Unsupported Romance on the Rim quest notification.");
            harmony.Patch(method,
                prefix: new HarmonyMethod(typeof(QuestNotificationPatch), nameof(Prefix)) { priority = Priority.First },
                postfix: new HarmonyMethod(typeof(QuestNotificationPatch), nameof(Postfix)) { priority = Priority.Last });
            Log.Message("[Upstream Compat Bridge] Romance on the Rim quest outcome popups shown only to the owning colony.");
        }

        internal static void Prefix(out RotRDialogVisibility.Snapshot __state) =>
            __state = MP.IsInMultiplayer ? RotRDialogVisibility.Capture() : null;

        internal static void Postfix(RotRDialogVisibility.Snapshot __state) =>
            RotRDialogVisibility.HideNewIfNotMine(__state);
    }
}
