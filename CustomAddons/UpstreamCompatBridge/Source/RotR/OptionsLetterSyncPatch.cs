using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace UpstreamCompatBridge.RotR
{
    // Romance on the Rim's ChoiceLetter_Options (orphan lovers, adoption chance,
    // bond of freedom, kidney trade, ...) fires its quest signal straight from the
    // dialog button, on the clicking client only. The host never runs the quest's
    // Accept/Host/Reject parts, so the clicker's world diverges at once. Each button
    // is rerouted through a synchronized command carrying only the letter ID and
    // button index; the letter, signal and faction come from shared state.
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

        internal static void ChoicesPostfix(Letter __instance, ref IEnumerable<DiaOption> __result)
        {
            if (!MP.IsInMultiplayer || __instance.ArchivedOnly) return;
            __result = Wrap(__instance, __result);
        }

        static IEnumerable<DiaOption> Wrap(Letter letter, IEnumerable<DiaOption> original)
        {
            int buttons = buttonNames(letter)?.Count ?? 0;
            int index = 0;
            foreach (var option in original)
            {
                // The first ButtonNames.Count options are the signal buttons; the
                // trailing jump/postpone options are purely local and stay as is.
                if (index < buttons)
                {
                    int button = index, id = letter.ID;
                    option.action = () => Choose(id, button);
                }
                index++;
                yield return option;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Choose(int letterId, int button)
        {
            if (!MP.IsInMultiplayer || !MP.IsExecutingSyncCommand) return;
            Letter letter = null;
            foreach (var candidate in Find.LetterStack.LettersListForReading)
                if (candidate.ID == letterId && letterType.IsInstanceOfType(candidate)) { letter = candidate; break; }
            // The first executed decision removes the letter, so a repeated click or
            // an expired/answered offer finds nothing and cannot replay the signal.
            if (letter == null)
            { Log.Message("[Upstream Compat Bridge] Option letter " + letterId + " was no longer active when the command executed."); return; }
            var list = signals(letter);
            string signal = list != null && button >= 0 && button < list.Count ? list[button] : null;
            if (signal != null) Find.SignalManager.SendSignal(new Signal(signal));
            Find.LetterStack.RemoveLetter(letter);
        }
    }
}
