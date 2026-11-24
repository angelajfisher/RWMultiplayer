using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Multiplayer.Client;
using RimWorld;
using Verse;

namespace MultiplayerQuestFactionFix;

public static class ActionableLetters
{
    private static readonly Dictionary<Type, FieldInfo> questFields = new();

    // Modded offers can inherit LetterWithTimeout directly instead of ChoiceLetter.
    public static Quest QuestFor(Letter letter)
    {
        if (letter == null) return null;
        if (letter is ChoiceLetter choice) return choice.quest;
        var type = letter.GetType();
        if (!questFields.TryGetValue(type, out var field))
        {
            field = AccessTools.Field(type, "quest");
            if (field?.FieldType != typeof(Quest)) field = null;
            questFields[type] = field;
        }
        return field?.GetValue(letter) as Quest;
    }

    public static bool IsActionable(Letter letter) => letter is not StandardLetter && QuestFor(letter) != null;

    public static bool VisibleToViewer(Letter letter)
    {
        if (!QuestOwnership.Enabled) return true;
        var quest = QuestFor(letter);
        if (quest == null) return true;
        var viewer = Multiplayer.Client.Multiplayer.RealPlayerFaction;
        // Pending decisions remain in shared simulation state. Suppress only
        // this viewer's presentation, including ownerless/public replayed offers.
        if (viewer != null && viewer == Multiplayer.Client.Multiplayer.game?.worldComp?.spectatorFaction) return false;
        // Offer icons are informational, including ones restored from a host's
        // old active-letter snapshot. Real pending choice letters are untouched.
        if (letter is NewQuestLetter && (QuestOfferNotices.IsObsolete(quest) || QuestOfferNotices.IsDismissed(quest,viewer))) return false;
        // Ordinary quest-offer letters can open the same acceptance UI.
        if (letter is StandardLetter || letter is NewQuestLetter) return QuestOwnership.ShouldShow(quest, viewer);
        var owner = QuestOwnership.Owner(quest);
        return owner == null || owner == viewer;
    }
}
