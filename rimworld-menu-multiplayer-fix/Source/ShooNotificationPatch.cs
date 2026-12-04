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
    internal static class ShooNotificationPatch
    {
        internal static readonly MethodInfo OriginalMessage = AccessTools.Method(typeof(Messages), nameof(Messages.Message),
            new[] { typeof(string), typeof(LookTargets), typeof(MessageTypeDef), typeof(bool) });
        internal static readonly MethodInfo Replacement = AccessTools.Method(typeof(ShooNotificationPatch), nameof(ShowWarning));

        internal static void Install(Harmony harmony)
        {
            var type = AccessTools.TypeByName("Shoo.Designator_Shoo");
            if (type == null) return;
            var original = AccessTools.DeclaredMethod(type, "FinalizeDesignationSucceeded", Type.EmptyTypes);
            if (original == null || original.IsStatic || original.ReturnType != typeof(void) || OriginalMessage == null)
                throw new InvalidOperationException("Unsupported Shoo warning signature.");
            harmony.Patch(original, transpiler: new HarmonyMethod(typeof(ShooNotificationPatch), nameof(Transpiler)));
            Log.Message("[MenuMultiplayerFix] Shoo command warnings no longer allocate shared historical message IDs in multiplayer.");
        }

        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var codes = instructions.ToList();
            var calls = codes.Where(c => (c.opcode == OpCodes.Call || c.opcode == OpCodes.Callvirt) && Equals(c.operand, OriginalMessage)).ToList();
            if (calls.Count != 1)
                throw new InvalidOperationException("Expected exactly one Shoo warning message call; found " + calls.Count);
            // Replace only this call, retaining its arguments, labels and exception blocks.
            calls[0].opcode = OpCodes.Call;
            calls[0].operand = Replacement;
            return codes;
        }

        internal static void ShowWarning(string text, LookTargets targets, MessageTypeDef def, bool historical)
        {
            // The warning depends on a local pending-designation list. MP assigns
            // nonhistorical messages local negative IDs instead of shared IDs.
            // Keep the warning visible and let Shoo perform its usual list cleanup.
            Messages.Message(text, targets, def, MP.IsInMultiplayer ? false : historical);
        }
    }
}
