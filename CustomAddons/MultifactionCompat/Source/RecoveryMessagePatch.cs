using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Multiplayer.API;
using Verse;

namespace MultifactionCompat;

// The notification is viewer-dependent, so its message ID must also be local.
internal static class RecoveryMessagePatch
{
    internal static readonly MethodInfo Original = AccessTools.Method(typeof(Messages), nameof(Messages.Message),
        new[] { typeof(string), typeof(LookTargets), typeof(MessageTypeDef), typeof(bool) });
    internal static readonly MethodInfo Replacement = AccessTools.Method(typeof(RecoveryMessagePatch), nameof(ShowMessage));

    internal static void Install(Harmony harmony)
    {
        var target = AccessTools.DeclaredMethod(typeof(Pawn_HealthTracker), "MakeUndowned");
        if (target == null || Original == null || Replacement == null)
            throw new InvalidOperationException("Recovery notification target or message overload is missing.");
        harmony.Patch(target, transpiler: new HarmonyMethod(typeof(RecoveryMessagePatch), nameof(Transpiler)));
        Log.Message("[MP Multifaction Compat] Recovery notifications use local message IDs in multiplayer.");
    }

    internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var codes = instructions.ToList();
        var calls = codes.Where(c => (c.opcode == OpCodes.Call || c.opcode == OpCodes.Callvirt) && Equals(c.operand, Original)).ToList();
        if (calls.Count != 1)
            throw new InvalidOperationException("Expected one recovery notification call, found " + calls.Count);
        calls[0].opcode = OpCodes.Call;
        calls[0].operand = Replacement;
        return codes;
    }

    internal static void ShowMessage(string text, LookTargets targets, MessageTypeDef def, bool historical)
        => Messages.Message(text, targets, def, MP.IsInMultiplayer ? false : historical);
}
