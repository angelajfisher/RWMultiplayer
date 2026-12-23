using System;
using HarmonyLib;
using Multiplayer.Client;
using RimWorld;
using Verse;
using MP = Multiplayer.Client.Multiplayer;

namespace MultifactionCompat;

// [LFS] UI Rethemed - Quests replaces the quest tab. It lists quests from its own
// QuestData.PageOf instead of ShouldListNow, and its Dismiss writes quest.dismissed
// directly instead of going through the button Multiplayer watches.
[StaticConstructorOnStartup]
internal static class UiRethemedQuestsPatch
{
    private static Quest choosingForQuest;

    static UiRethemedQuestsPatch()
    {
        var data = AccessTools.TypeByName("UIRethemed.Quests.QuestData");
        var tab = AccessTools.TypeByName("UIRethemed.Quests.QuestsTab");
        if (data == null && tab == null) return;

        var pageOf = AccessTools.Method(data, "PageOf");
        var dismiss = AccessTools.Method(tab, "Dismiss", new[] { typeof(Quest) });
        var accept = AccessTools.Method(tab, "Accept", new[] { typeof(Quest), typeof(Action), typeof(bool) });
        if (pageOf == null || dismiss == null || accept == null)
            Log.Error("[MP Quest Faction Fix] UI Rethemed - Quests changed: " +
                (pageOf == null ? "other colonies' quests will be visible. " : "") +
                (dismiss == null ? "Dismissing a quest will not sync. " : "") +
                (accept == null ? "Quest reward selection will not sync." : ""));

        var harmony = new Harmony(MultifactionCompatMod.HarmonyId + ".uirethemedquests");
        if (pageOf != null)
            harmony.Patch(pageOf, prefix: new HarmonyMethod(typeof(UiRethemedQuestsPatch), nameof(PageOfPrefix)));
        if (accept != null)
        {
            Sync.RegisterSyncMethod(typeof(UiRethemedQuestsPatch), nameof(ChooseReward));
            harmony.Patch(accept, prefix: new HarmonyMethod(typeof(UiRethemedQuestsPatch), nameof(AcceptPrefix)));
            harmony.Patch(AccessTools.Method(typeof(QuestPart_Choice), nameof(QuestPart_Choice.Choose)),
                prefix: new HarmonyMethod(typeof(UiRethemedQuestsPatch), nameof(ChoosePrefix)));
        }
        if (dismiss != null)
        {
            Sync.RegisterSyncMethod(typeof(UiRethemedQuestsPatch), nameof(SetDismissed));
            harmony.Patch(dismiss, prefix: new HarmonyMethod(typeof(UiRethemedQuestsPatch), nameof(DismissPrefix)));
        }
    }

    // The mod's callback runs locally before the synced Quest.Accept. Queue the
    // choice first, so acceptance sees the same chosen reward on every peer.
    private static void AcceptPrefix(Quest quest, ref Action beforeAccepting)
    {
        if (MP.Client == null || beforeAccepting == null) return;
        var original = beforeAccepting;
        beforeAccepting = () =>
        {
            var previous = choosingForQuest;
            choosingForQuest = quest;
            try { original(); }
            finally { choosingForQuest = previous; }
        };
    }

    private static bool ChoosePrefix(QuestPart_Choice __instance, QuestPart_Choice.Choice choice)
    {
        if (MP.Client == null || choosingForQuest == null || __instance.quest != choosingForQuest) return true;
        int index = __instance.choices.IndexOf(choice);
        if (index < 0)
        {
            Log.Error("[MP Quest Faction Fix] UI Rethemed selected an unknown quest reward; choice was not applied.");
            return false;
        }
        ChooseReward(__instance, index);
        return false;
    }

    private static void ChooseReward(QuestPart_Choice part, int index)
    {
        if (part?.quest == null || index < 0 || index >= part.choices.Count ||
            (QuestOwnership.Enabled && !QuestAcceptancePatch.CanAccept(part.quest, Faction.OfPlayer))) return;
        part.Choose(part.choices[index]);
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
