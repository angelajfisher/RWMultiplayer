using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace Desynctegrator
{
    internal static class DeepSnowMapPatch
    {
        private static readonly MethodInfo CurrentMap = AccessTools.PropertyGetter(typeof(Find), nameof(Find.CurrentMap));
        private static readonly MethodInfo ThingMap = AccessTools.PropertyGetter(typeof(Thing), nameof(Thing.Map));

        internal static void Install(Harmony harmony)
        {
            Type type = AccessTools.TypeByName("VEE.DeepSnow");
            if (type == null) return;
            MethodInfo destroy = AccessTools.DeclaredMethod(type, "Destroy", new[] { typeof(DestroyMode) });
            if (destroy == null || CurrentMap == null || ThingMap == null)
                throw new MissingMethodException("Unsupported Vanilla Events Expanded DeepSnow.Destroy map lookup.");
            harmony.Patch(destroy, transpiler: new HarmonyMethod(typeof(DeepSnowMapPatch), nameof(Transpiler)));
            Log.Message("[Desynctegrator] Vanilla Events Expanded deep snow now updates its own map when destroyed.");
        }

        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> source)
        {
            var codes = source.ToList();
            int replaced = 0;
            for (int i = 0; i < codes.Count; i++)
            {
                var call = codes[i];
                if ((call.opcode != OpCodes.Call && call.opcode != OpCodes.Callvirt) ||
                    !Equals(call.operand, CurrentMap)) continue;

                var instance = new CodeInstruction(OpCodes.Ldarg_0);
                instance.labels.AddRange(call.labels);
                call.labels.Clear();
                instance.blocks.AddRange(call.blocks);
                call.blocks.Clear();
                codes.Insert(i, instance);
                codes[i + 1] = new CodeInstruction(OpCodes.Callvirt, ThingMap);
                replaced++;
                i++;
            }
            if (replaced != 1)
                throw new InvalidOperationException("Expected one VEE.DeepSnow.Destroy current-map lookup, found " + replaced);
            return codes;
        }
    }
}
