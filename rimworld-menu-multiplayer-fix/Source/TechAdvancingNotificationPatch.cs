using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Multiplayer.API;
using Verse;

namespace MenuMultiplayerFix
{
    internal static class TechAdvancingNotificationPatch
    {
        internal static readonly MethodInfo Receive = AccessTools.Method(typeof(LetterStack), nameof(LetterStack.ReceiveLetter),
            new[] { typeof(TaggedString), typeof(TaggedString), typeof(LetterDef), typeof(string), typeof(int), typeof(bool) });
        internal static readonly MethodInfo Replacement = AccessTools.Method(typeof(TechAdvancingNotificationPatch), nameof(ReceiveNotification));

        internal static void Install(Harmony harmony)
        {
            var type = AccessTools.TypeByName("TechAdvancing.TA_ResearchManager");
            if (type == null) return;
            var original = AccessTools.DeclaredMethod(type, "Postfix", Type.EmptyTypes);
            if (original == null || !original.IsStatic || original.ReturnType != typeof(void) || Receive == null)
                throw new InvalidOperationException("Unsupported Tech Advancing research notification signature.");
            harmony.Patch(original, transpiler: new HarmonyMethod(typeof(TechAdvancingNotificationPatch), nameof(Transpiler)));
            Log.Message("[MenuMultiplayerFix] Tech Advancing timing-dependent tech-level letters suppressed in multiplayer; research and tech-level calculations unchanged.");
        }

        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var codes = instructions.ToList();
            var calls = codes.Where(c => (c.opcode == OpCodes.Call || c.opcode == OpCodes.Callvirt) && Equals(c.operand, Receive)).ToList();
            if (calls.Count != 1)
                throw new InvalidOperationException("Expected exactly one Tech Advancing tech-level letter call; found " + calls.Count);
            // Preserve the original stack arguments, labels and exception blocks.
            // Static replacement takes the original instance as its first argument.
            calls[0].opcode = OpCodes.Call;
            calls[0].operand = Replacement;
            return codes;
        }

        internal static void ReceiveNotification(LetterStack stack, TaggedString title, TaggedString text,
            LetterDef def, string debugInfo, int delayTicks, bool playSound)
        {
            // The original branch depends on wall-clock time and unsaved static
            // flags. Suppress BEFORE LetterMaker allocates a shared letter ID.
            // Ordinary research-completion letters never pass through this shim.
            if (MP.IsInMultiplayer) return;
            stack.ReceiveLetter(title, text, def, debugInfo, delayTicks, playSound);
        }
    }
}
