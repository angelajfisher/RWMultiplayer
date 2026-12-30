using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Multiplayer.API;
using Verse;

namespace Desynctegrator
{
    // Cut Plants Before Building's optional special-tree warning may be shown
    // on only one peer. It must not allocate a shared historical message ID.
    internal static class CutPlantsNotificationPatch
    {
        internal static readonly MethodInfo OriginalMessage = AccessTools.Method(typeof(Messages), nameof(Messages.Message),
            new[] { typeof(string), typeof(LookTargets), typeof(MessageTypeDef), typeof(bool) });
        internal static readonly MethodInfo Replacement = AccessTools.Method(typeof(CutPlantsNotificationPatch), nameof(ShowWarning));

        internal static void Install(Harmony harmony)
        {
            var type = AccessTools.TypeByName("CutPlantsBeforeBuilding.Util");
            if (type == null) return;
            var original = AccessTools.DeclaredMethod(type, "DesignatePlant", new[] { typeof(IntVec3), typeof(Map) });
            if (original == null || !original.IsStatic || original.ReturnType != typeof(void) || OriginalMessage == null)
                throw new InvalidOperationException("Unsupported Cut Plants Before Building warning signature.");
            harmony.Patch(original, transpiler: new HarmonyMethod(typeof(CutPlantsNotificationPatch), nameof(Transpiler)));
            Log.Message("[Desynctegrator] Cut Plants Before Building special-tree warnings use local message IDs in multiplayer.");
        }
        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var codes = instructions.ToList();
            var calls = codes.Where(c => (c.opcode == OpCodes.Call || c.opcode == OpCodes.Callvirt) && Equals(c.operand, OriginalMessage)).ToList();
            if (calls.Count != 1) throw new InvalidOperationException("Expected one special-tree warning call; found " + calls.Count);
            calls[0].opcode = OpCodes.Call; calls[0].operand = Replacement; return codes;
        }
        internal static void ShowWarning(string text, LookTargets targets, MessageTypeDef def, bool historical)
            => Messages.Message(text, targets, def, MP.IsInMultiplayer ? false : historical);
    }
}
