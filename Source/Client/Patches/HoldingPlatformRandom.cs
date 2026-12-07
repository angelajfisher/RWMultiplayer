using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches
{
    // Holding-platform animation rolls are presentation-only, but vanilla runs them against
    // the map's shared simulation RNG. Isolate those rolls so local rendering state cannot
    // shift the RNG stream used by gameplay.
    [HarmonyPatch(typeof(Building_HoldingPlatform), "Tick")]
    static class HoldingPlatformVisualTickRandom
    {
        static readonly MethodInfo mtbEventOccurs = AccessTools.Method(
            typeof(Rand), nameof(Rand.MTBEventOccurs), [typeof(float), typeof(float), typeof(float)]);

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> code = instructions.ToList();
            int[] calls = code
                .Select((instruction, index) => (instruction, index))
                .Where(item => item.instruction.Calls(mtbEventOccurs))
                .Select(item => item.index)
                .ToArray();

            // Tick has one gameplay roll (electrical damage) followed by the animation roll.
            // If vanilla changes this method, leave it untouched instead of isolating the wrong call.
            if (calls.Length != 2)
            {
                Log.Error($"[Multiplayer] Expected 2 MTBEventOccurs calls in {nameof(Building_HoldingPlatform)}.Tick, found {calls.Length}; visual RNG isolation was not applied.");
                return code;
            }

            int index = calls[1];
            CodeInstruction call = code[index];
            CodeInstruction loadPlatform = new(OpCodes.Ldarg_0);
            loadPlatform.MoveLabelsFrom(call);
            loadPlatform.MoveBlocksFrom(call);
            call.labels.Clear();
            call.blocks.Clear();
            call.operand = AccessTools.Method(typeof(HoldingPlatformVisualTickRandom), nameof(VisualEventOccurs));

            code.Insert(index, loadPlatform);
            return code;
        }

        static bool VisualEventOccurs(float mtb, float mtbUnit, float ticksSinceLastCheck, Building_HoldingPlatform platform)
        {
            if (Multiplayer.Client == null)
                return Rand.MTBEventOccurs(mtb, mtbUnit, ticksSinceLastCheck);

            Rand.PushState(Seed(platform, 1));
            try
            {
                return Rand.MTBEventOccurs(mtb, mtbUnit, ticksSinceLastCheck);
            }
            finally
            {
                Rand.PopState();
            }
        }

        internal static int Seed(Building_HoldingPlatform platform, int salt)
        {
            int seed = Gen.HashCombineInt(platform.thingIDNumber, platform.Map?.uniqueID ?? 0);
            seed = Gen.HashCombineInt(seed, Find.TickManager.TicksGame);
            seed = Gen.HashCombineInt(seed, Find.World.ConstantRandSeed);
            return Gen.HashCombineInt(seed, salt);
        }
    }

    [HarmonyPatch(typeof(Building_HoldingPlatform), "UpdateAnimation")]
    static class HoldingPlatformAnimationRandom
    {
        static void Prefix(Building_HoldingPlatform __instance, ref bool __state)
        {
            if (Multiplayer.Client == null)
                return;

            Rand.PushState(HoldingPlatformVisualTickRandom.Seed(__instance, 2));
            __state = true;
        }

        static Exception Finalizer(Exception __exception, bool __state)
        {
            if (__state)
                Rand.PopState();

            return __exception;
        }
    }
}
