using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;
using MPClient = Multiplayer.Client.Multiplayer;

namespace UpstreamCompatBridge.RotR
{
    // Letter IDs already answered. Shared and saved: a consumed offer must never be answerable
    // again, whatever any client's local letter stack looks like.
    public sealed class OptionsLetterLedger : GameComponent
    {
        private List<int> consumed = new();
        public OptionsLetterLedger(Game game) { }
        public bool Contains(int letterId) => consumed.Contains(letterId);
        public void Consume(int letterId) { if (!Contains(letterId)) consumed.Add(letterId); }
        public override void ExposeData()
        {
            Scribe_Collections.Look(ref consumed, "rotrConsumedOptionLetters", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit) consumed ??= new();
        }
    }

    // Romance on the Rim's ChoiceLetter_Options (orphan lovers, adoption chance, bond of freedom,
    // kidney trade, ...) fires its quest signal straight from the dialog button, on the clicking
    // client only. Each button is rerouted through a synchronized command carrying only the quest
    // ID and button index. Multiplayer removes a colony's letters from every other peer's active
    // letter stack, so the command resolves the letter from the shared per-faction archives (like
    // the diplomatic marriage offers) rather than from any client's stack.
    internal static class OptionsLetterSyncPatch
    {
        static Type letterType;
        static AccessTools.FieldRef<object, List<string>> signals, buttonNames;

        internal static void Install(Harmony harmony)
        {
            letterType = AccessTools.TypeByName("RomanceOnTheRim.ChoiceLetter_Options");
            if (letterType == null) return;
            var field = AccessTools.Field(letterType, "Signals");
            var names = AccessTools.Field(letterType, "ButtonNames");
            var choices = AccessTools.PropertyGetter(letterType, "Choices");
            if (field?.FieldType != typeof(List<string>) || names?.FieldType != typeof(List<string>)
                || choices == null || !typeof(IEnumerable<DiaOption>).IsAssignableFrom(choices.ReturnType))
                throw new InvalidOperationException("Unsupported Romance on the Rim options letter.");
            signals = AccessTools.FieldRefAccess<List<string>>(letterType, "Signals");
            buttonNames = AccessTools.FieldRefAccess<List<string>>(letterType, "ButtonNames");
            MP.RegisterSyncMethod(typeof(OptionsLetterSyncPatch), nameof(Choose)).SetContext(SyncContext.CurrentMap);
            harmony.Patch(choices, postfix: new HarmonyMethod(typeof(OptionsLetterSyncPatch), nameof(ChoicesPostfix)));
            Log.Message("[Upstream Compat Bridge] Romance on the Rim option letters synchronized.");
        }

        internal static void ChoicesPostfix(ChoiceLetter __instance, ref IEnumerable<DiaOption> __result)
        {
            if (!MP.IsInMultiplayer || __instance.ArchivedOnly || __instance.quest == null) return;
            __result = Wrap(__instance, __result);
        }

        static IEnumerable<DiaOption> Wrap(ChoiceLetter letter, IEnumerable<DiaOption> original)
        {
            int buttons = buttonNames(letter)?.Count ?? 0;
            int index = 0;
            foreach (var option in original)
            {
                // The first ButtonNames.Count options are the signal buttons; the
                // trailing jump/postpone options are purely local and stay as is.
                if (index < buttons)
                {
                    int button = index, questId = letter.quest.id;
                    option.action = () => Choose(questId, button);
                }
                index++;
                yield return option;
            }
        }

        // Earliest pending options letter for the quest across every colony's archive.
        static Letter Resolve(int questId)
        {
            var ledger = Current.Game.GetComponent<OptionsLetterLedger>();
            Letter result = null;
            foreach (var data in MPClient.game.worldComp.factionData.Values)
                foreach (var archivable in data.history.archive.ArchivablesListForReading)
                {
                    if (archivable is not ChoiceLetter letter || !letterType.IsInstanceOfType(letter)
                        || letter.quest == null || letter.quest.id != questId || letter.quest.Historical
                        || letter.TimeoutPassed || ledger.Contains(letter.ID)) continue;
                    if (result == null || letter.ID < result.ID) result = letter;
                }
            return result;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Choose(int questId, int button)
        {
            if (!MP.IsInMultiplayer || !MP.IsExecutingSyncCommand) return;
            var letter = Resolve(questId);
            // The first executed decision consumes the letter, so a repeated click or an
            // expired/answered offer finds nothing and cannot replay the signal.
            if (letter == null)
            { Log.Message("[Upstream Compat Bridge] No pending option letter for quest " + questId + " when the command executed."); return; }
            Current.Game.GetComponent<OptionsLetterLedger>().Consume(letter.ID);
            var list = signals(letter);
            string signal = list != null && button >= 0 && button < list.Count ? list[button] : null;
            if (signal != null) Find.SignalManager.SendSignal(new Signal(signal));
            // Present only on the owning colony's peers; removing an absent letter is harmless.
            Find.LetterStack.RemoveLetter(letter);
        }
    }
}
