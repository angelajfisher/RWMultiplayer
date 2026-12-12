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
    // client only. Each button is rerouted through a synchronized command carrying only the letter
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
                    int button = index, letterId = letter.ID;
                    option.action = () => Choose(letterId, button);
                }
                index++;
                yield return option;
            }
        }

        // Earliest pending options letter for the quest across every colony's archive.
        static bool Pending(Letter archived, OptionsLetterLedger ledger) =>
            archived is ChoiceLetter letter && letterType.IsInstanceOfType(letter) && letter.quest != null
            && !letter.quest.Historical && !letter.TimeoutPassed && !ledger.Contains(letter.ID);

        // The exact letter that was clicked, found in any colony's archive.
        static ChoiceLetter Resolve(int letterId, OptionsLetterLedger ledger)
        {
            foreach (var data in MPClient.game.worldComp.factionData.Values)
                foreach (var archivable in data.history.archive.ArchivablesListForReading)
                    if (archivable is ChoiceLetter letter && letter.ID == letterId && Pending(letter, ledger))
                        return letter;
            return null;
        }

        static bool SameSignals(List<string> a, List<string> b)
        {
            if (a == null || b == null || a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Choose(int letterId, int button)
        {
            if (!MP.IsInMultiplayer || !MP.IsExecutingSyncCommand) return;
            var ledger = Current.Game.GetComponent<OptionsLetterLedger>();
            var letter = Resolve(letterId, ledger);
            // The first executed decision consumes the letter, so a repeated click or an
            // expired/answered offer finds nothing and cannot replay the signal.
            if (letter == null)
            { Log.Message("[Upstream Compat Bridge] Option letter " + letterId + " was no longer pending when the command executed."); return; }
            // Validate before consuming anything: a malformed command must leave the offer
            // pending so a later valid click is not rejected by the ledger.
            var list = signals(letter);
            if (list == null || button < 0 || button >= list.Count || list[button] == null)
            { Log.Message("[Upstream Compat Bridge] Option letter " + letterId + " has no signal for button " + button + "; offer left pending."); return; }
            string signal = list[button];
            ledger.Consume(letter.ID);
            // Another colony may hold its own copy of the same offer (same quest, same signals):
            // answering one answers them all, so the quest's signal can only fire once.
            foreach (var data in MPClient.game.worldComp.factionData.Values)
                foreach (var archivable in data.history.archive.ArchivablesListForReading)
                    if (archivable is ChoiceLetter copy && copy != letter && Pending(copy, ledger)
                        && copy.quest == letter.quest && SameSignals(signals(copy), list))
                    {
                        ledger.Consume(copy.ID);
                        Find.LetterStack.RemoveLetter(copy);
                    }
            Find.SignalManager.SendSignal(new Signal(signal));
            // Present only on the owning colony's peers; removing an absent letter is harmless.
            Find.LetterStack.RemoveLetter(letter);
        }
    }
}
