using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace MenuMultiplayerFix
{
    internal static class SeasonNotificationPatch
    {
        internal static readonly MethodInfo OriginalMessage = AccessTools.Method(typeof(Messages), nameof(Messages.Message),
            new[] { typeof(string), typeof(MessageTypeDef), typeof(bool) });
        internal static readonly MethodInfo Replacement = AccessTools.Method(typeof(SeasonNotificationPatch), nameof(ShowSeasonMessage));

        internal static void Install(Harmony harmony)
        {
            var tick = AccessTools.DeclaredMethod(typeof(DateNotifier), nameof(DateNotifier.DateNotifierTick));
            if (tick == null || OriginalMessage == null || Replacement == null)
                throw new InvalidOperationException("Unsupported season notification signature.");
            harmony.Patch(tick, transpiler: new HarmonyMethod(typeof(SeasonNotificationPatch), nameof(Transpiler)));
            Log.Message("[MenuMultiplayerFix] Season-start notifications no longer allocate shared message IDs in multiplayer.");
        }

        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var codes = instructions.ToList();
            var calls = codes.Where(c => (c.opcode == OpCodes.Call || c.opcode == OpCodes.Callvirt) && Equals(c.operand, OriginalMessage)).ToList();
            if (calls.Count != 1)
                throw new InvalidOperationException("Expected exactly one season message call; found " + calls.Count);
            calls[0].opcode = OpCodes.Call;
            calls[0].operand = Replacement;
            return codes;
        }

        internal static void ShowSeasonMessage(string text, MessageTypeDef def, bool historical)
        {
            // DateNotifier picks a home map and timezone from the local player faction.
            // A season toast can therefore occur on only one peer. Its Message ctor
            // allocates a shared ID even if historical is false, so skip the call.
            if (MP.IsInMultiplayer) return;
            Messages.Message(text, def, historical);
        }
    }
}
