using System;
using HarmonyLib;
using Verse;

namespace UpstreamCompatBridge.RotR
{
    // QuestUtils.SendNotification opens a modal "Outcome" dialog from quest simulation code, so
    // every player got a popup for every other colony's orphan/adoption/trade outcome. It is
    // now shown only to the colony the quest ran for. Presentation only: no simulation state.
    internal static class QuestNotificationPatch
    {
        internal static void Install(Harmony harmony)
        {
            var type = AccessTools.TypeByName("RomanceOnTheRim.QuestUtils");
            if (type == null) return;
            var method = AccessTools.DeclaredMethod(type, "SendNotification", new[] { typeof(string), typeof(string), typeof(string) });
            if (method == null || method.ReturnType != typeof(void))
                throw new InvalidOperationException("Unsupported Romance on the Rim quest notification.");
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(QuestNotificationPatch), nameof(Prefix)) { priority = Priority.First });
            Log.Message("[Upstream Compat Bridge] Romance on the Rim quest outcome popups limited to the owning colony.");
        }

        internal static bool Prefix() => RotRVisibility.IsLocalColonyContext();
    }
}
