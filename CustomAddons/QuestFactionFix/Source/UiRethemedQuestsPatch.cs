using System;
using HarmonyLib;
using Multiplayer.Client;
using RimWorld;
using Verse;
using MP = Multiplayer.Client.Multiplayer;

namespace MultiplayerQuestFactionFix;

// [LFS] UI Rethemed - Quests replaces the quest tab. It lists quests from its own
// QuestData.PageOf instead of ShouldListNow, and its Dismiss writes quest.dismissed
// directly instead of going through the button Multiplayer watches.
[StaticConstructorOnStartup]
internal static class UiRethemedQuestsPatch
{
    static UiRethemedQuestsPatch()
    {
        var data = AccessTools.TypeByName("UIRethemed.Quests.QuestData");
        var tab = AccessTools.TypeByName("UIRethemed.Quests.QuestsTab");
        if (data == null && tab == null) return;

        var pageOf = AccessTools.Method(data, "PageOf");
        var dismiss = AccessTools.Method(tab, "Dismiss", new[] { typeof(Quest) });
        if (pageOf == null || dismiss == null)
            Log.Error("[MP Quest Faction Fix] UI Rethemed - Quests changed: " +
                (pageOf == null ? "other colonies' quests will be visible. " : "") +
                (dismiss == null ? "Dismissing a quest will not sync." : ""));

        var harmony = new Harmony(QuestFactionFixMod.HarmonyId + ".uirethemedquests");
        if (pageOf != null)
            harmony.Patch(pageOf, prefix: new HarmonyMethod(typeof(UiRethemedQuestsPatch), nameof(PageOfPrefix)));
        if (dismiss != null)
        {
            Sync.RegisterSyncMethod(typeof(UiRethemedQuestsPatch), nameof(SetDismissed));
            harmony.Patch(dismiss, prefix: new HarmonyMethod(typeof(UiRethemedQuestsPatch), nameof(DismissPrefix)));
        }
    }

    private static bool PageOfPrefix(Quest quest, ref bool __result)
    {
        if (!QuestOwnership.Enabled || QuestOwnership.ShouldShow(quest, MP.RealPlayerFaction)) return true;
        __result = false;
        return false;
    }

    // Deleting a finished quest only sets hiddenInUI, which vanilla Multiplayer
    // also leaves unsynced, so that path stays with the original.
    private static bool DismissPrefix(Quest quest)
    {
        if (MP.Client == null || quest.Historical) return true;
        var dismissed = !quest.dismissed;
        SetDismissed(quest, dismissed);
        // Match the original: drop a dismissed quest from the details panel.
        if (dismissed && Find.WindowStack.WindowOfType<MainTabWindow_Quests>() is { } window)
            window.selected = null;
        return false;
    }

    private static void SetDismissed(Quest quest, bool dismissed)
    {
        quest.dismissed = dismissed;
        foreach (var subquest in quest.GetSubquests())
            subquest.dismissed = dismissed;
    }
}
