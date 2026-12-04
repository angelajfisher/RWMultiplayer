using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using UnityEngine;
using Verse;

namespace MenuMultiplayerFix
{
    internal static class DiplomaticMarriagePatch
    {
        static Type letterType;
        static FieldInfo dialogLetter, selection, questField, suitorField, acceptField, rejectField, awayField;
        static MethodInfo eligible, showTooltip, resolveSharedOffer;
        static FieldInfo goodwillCurve;

        static FieldInfo Field(Type type, string name, Type expected)
        {
            var field = AccessTools.Field(type, name);
            if (field == null || field.FieldType != expected)
                throw new InvalidOperationException("Unsupported diplomatic marriage field: " + name);
            return field;
        }

        internal static void Install(Harmony harmony)
        {
            var dialog = AccessTools.TypeByName("RomanceOnTheRim.Dialog_DiplomaticMarriage");
            if (dialog == null) return;
            letterType = AccessTools.TypeByName("RomanceOnTheRim.DialogLetter_DiplomaticMarriage");
            if (letterType == null) throw new InvalidOperationException("Missing diplomatic marriage letter type.");
            dialogLetter = Field(dialog, "letter", typeof(Letter));
            selection = Field(dialog, "betrothed", typeof(Pawn));
            questField = Field(letterType, "quest", typeof(Quest));
            suitorField = Field(letterType, "suitor", typeof(Pawn));
            acceptField = Field(letterType, "acceptSignal", typeof(string));
            rejectField = Field(letterType, "rejectSignal", typeof(string));
            awayField = Field(letterType, "isAway", typeof(bool));
            eligible = AccessTools.DeclaredMethod(dialog, "AcceptButtonActive", Type.EmptyTypes);
            var buttons = AccessTools.DeclaredMethod(dialog, "AddRejectAndAcceptButtons", new[] { typeof(Rect), typeof(Rect) });
            if (buttons == null || buttons.ReturnType != typeof(void) || eligible?.ReturnType != typeof(bool))
                throw new InvalidOperationException("Unsupported diplomatic marriage dialog methods.");
            showTooltip = AccessTools.DeclaredMethod(dialog, "ShowTooltipInMiddle", new[] { typeof(string), typeof(Rect), typeof(Rect) });
            goodwillCurve = Field(AccessTools.TypeByName("RomanceOnTheRim.QuestUtils"), "GoodWillMarketValueCurve", typeof(SimpleCurve));
            var offers = AccessTools.TypeByName("MultiplayerQuestFactionFix.DiplomaticMarriageOffers");
            resolveSharedOffer = offers == null ? null : AccessTools.DeclaredMethod(offers, "Resolve", new[] { typeof(int) });
            if (showTooltip == null) throw new InvalidOperationException("Missing diplomatic marriage tooltip renderer.");
            // Only a quest ID and selected pawn cross the network. Letter and signal
            // are resolved from shared state, never from another player's dialog.
            MP.RegisterSyncMethod(typeof(DiplomaticMarriagePatch), nameof(Decide)).SetContext(SyncContext.CurrentMap);
            harmony.Patch(buttons, prefix: new HarmonyMethod(typeof(DiplomaticMarriagePatch), nameof(Buttons)));
            Log.Message("[MenuMultiplayerFix] Diplomatic marriage acceptance and rejection synchronized.");
        }

        internal static bool Buttons(Window __instance, Rect rejectButtonRect, Rect acceptButtonRect)
        {
            if (!MP.IsInMultiplayer) return true;
            var letter = dialogLetter.GetValue(__instance) as Letter;
            var quest = letter == null ? null : questField.GetValue(letter) as Quest;
            if (quest == null) return false;
            if (Widgets.ButtonText(rejectButtonRect, "RotR_DiplomaticMarriage_RejectButton".Translate()))
            {
                Submit(__instance, quest, null, false);
                return false;
            }
            var partner = selection.GetValue(__instance) as Pawn;
            bool active = partner != null && (bool)eligible.Invoke(__instance, null);
            if (partner == null) showTooltip.Invoke(null, new object[] { "Select a pawn to accept this marriage.", acceptButtonRect, rejectButtonRect });
            if (partner != null)
            {
                string explanation = !active ? "RotR_DiplomaticMarriage_NotEligible".Translate().ToString()
                    : (bool)awayField.GetValue(letter)
                    ? "RotR_DiplomaticMarriageAway_ExpectedGoodWill".Translate(((SimpleCurve)goodwillCurve.GetValue(null)).Evaluate(partner.MarketValue)).ToString()
                    : null;
                if (explanation != null) showTooltip.Invoke(null, new object[] { explanation, acceptButtonRect, rejectButtonRect });
            }
            var oldColor = GUI.color;
            var oldEnabled = GUI.enabled;
            bool clicked;
            try
            {
                if (!active) GUI.color = Color.gray;
                GUI.enabled = oldEnabled && active;
                clicked = Widgets.ButtonText(acceptButtonRect, "RotR_DiplomaticMarriage_AcceptButton".Translate(), active: active);
            }
            finally { GUI.color = oldColor; GUI.enabled = oldEnabled; }
            if (clicked) Submit(__instance, quest, partner, true);
            // Suppress the entire original button handler, including its local
            // RemoveLetter and reject signal, not merely FinalizeBetrothedSelection.
            return false;
        }

        static void Reject(string reason, int questId)
        {
            Log.Message("[MenuMultiplayerFix] Diplomatic marriage quest " + questId + ": " + reason);
            Messages.Message(reason, MessageTypeDefOf.RejectInput, false);
        }

        internal static void Submit(Window dialog, Quest quest, Pawn partner, bool accept)
        {
            // The quest mod can veto Decide before our method body runs. Check its
            // resolver before closing the dialog, rather than silently losing the UI.
            if (quest.Historical)
            { Reject("This diplomatic marriage quest has already ended.", quest.id); return; }
            if (resolveSharedOffer != null && resolveSharedOffer.Invoke(null, new object[] { quest.id }) == null)
            { Reject("The quest mod cannot find a pending diplomatic marriage offer. It may have expired or already been answered. The dialog has been kept open.", quest.id); return; }
            Log.Message("[MenuMultiplayerFix] Submitting diplomatic marriage quest " + quest.id + ", accept=" + accept + ", partner=" + partner);
            Decide(quest.id, partner, accept);
            dialog.Close();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Decide(int questId, Pawn partner, bool accept)
        {
            if (!MP.IsInMultiplayer || !MP.IsExecutingSyncCommand) return;
            Letter letter = null;
            Quest quest = null;
            foreach (var candidate in Find.LetterStack.LettersListForReading)
            {
                if (!letterType.IsInstanceOfType(candidate)) continue;
                var candidateQuest = questField.GetValue(candidate) as Quest;
                if (candidateQuest != null && candidateQuest.id == questId)
                { letter = candidate; quest = candidateQuest; break; }
            }
            // Removal on the first executed decision makes subsequent decisions
            // idempotent and also rejects expired/removed letters after rejoining.
            if (letter == null || quest.Historical)
            { Reject("No active diplomatic marriage letter was available when the command executed.", questId); return; }
            var suitor = suitorField.GetValue(letter) as Pawn;
            if (accept && (suitor == null || suitor.Dead || suitor.Destroyed
                || partner == null || partner == suitor || partner.Dead || partner.Destroyed
                || !PawnsFinder.AllMaps_FreeColonistsSpawned.Contains(partner)
                || QuestUtility.IsQuestLodger(partner)
                || (partner.relations != null && partner.relations.SecondaryLovinChanceFactor(suitor) == 0f)))
            {
                Messages.Message("The selected diplomatic marriage partner is no longer eligible.", MessageTypeDefOf.RejectInput, false);
                return;
            }
            var signal = (string)(accept ? acceptField : rejectField).GetValue(letter);
            if (string.IsNullOrEmpty(signal))
            { Reject("The diplomatic marriage offer has no decision signal.", questId); return; }
            Find.LetterStack.RemoveLetter(letter);
            if (!accept)
            {
                Find.SignalManager.SendSignal(new Signal(signal));
                return;
            }
            suitor.relations?.AddDirectRelation(PawnRelationDefOf.Fiance, partner);
            Find.SignalManager.SendSignal(new Signal(signal, partner.Named("Betrothed")));
            if (!(bool)awayField.GetValue(letter) && suitor.Faction != null && suitor.Faction.def.techLevel <= TechLevel.Medieval)
                Messages.Message("RotR_DiplomaticMarriage_WaitForArrival".Translate(suitor.Named("suitor")), MessageTypeDefOf.PositiveEvent);
        }
    }
}
