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
    internal static class NiceBillPreviewPatch
    {
        static FieldInfo localIdsOverride;
        [ThreadStatic] static int depth;
        internal struct Scope { internal bool Active, PreviousOverride; }
        internal static readonly MethodInfo GeneratePawn = AccessTools.Method(typeof(PawnGenerator), nameof(PawnGenerator.GeneratePawn), new[] { typeof(PawnGenerationRequest) });
        internal static readonly MethodInfo PreviewPawn = AccessTools.Method(typeof(NiceBillPreviewPatch), nameof(GeneratePreviewPawn));

        internal static void Install(Harmony h)
        {
            var type = AccessTools.TypeByName("NiceBillTab.StatMechanoidWorker");
            if (type == null) return;
            var original = AccessTools.DeclaredMethod(type, "GetMechStats", new[] { typeof(ThingDef), typeof(ThingDef) });
            localIdsOverride = AccessTools.Field(AccessTools.TypeByName("Multiplayer.Client.Patches.UniqueIdsPatch"), "useLocalIdsOverride");
            if (original == null || !original.IsStatic || original.ReturnType.FullName != "NiceBillTab.StatMechanoidWorker+MechStats" ||
                localIdsOverride == null || !localIdsOverride.IsStatic || localIdsOverride.FieldType != typeof(bool))
                throw new InvalidOperationException("Unsupported Nice Bill Tab preview or Multiplayer local-ID API.");
            h.Patch(original,
                prefix: new HarmonyMethod(typeof(NiceBillPreviewPatch), nameof(Begin)) { priority = Priority.First },
                transpiler: new HarmonyMethod(typeof(NiceBillPreviewPatch), nameof(Transpiler)),
                finalizer: new HarmonyMethod(typeof(NiceBillPreviewPatch), nameof(End)) { priority = Priority.Last });
            // These callbacks can mutate the scenario. Only suppress while computing local previews.
            foreach (var name in new[] { "Notify_NewPawnGenerating", "Notify_PawnGenerated" })
            {
                var method = AccessTools.DeclaredMethod(typeof(Scenario), name);
                if (method == null) throw new MissingMethodException(typeof(Scenario).FullName, name);
                h.Patch(method, prefix: new HarmonyMethod(typeof(NiceBillPreviewPatch), nameof(AllowScenarioNotification)) { priority = Priority.First });
            }
            Log.Message("[MenuMultiplayerFix] Nice Bill Tab mech previews use local IDs and isolated RNG in multiplayer; fresh preview pawns cannot reuse world pawns or notify scenarios.");
        }
        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var codes = instructions.ToList();
            var calls = codes.Where(c => c.Calls(GeneratePawn)).ToList();
            if (calls.Count != 1) throw new InvalidOperationException("Expected one Nice Bill Tab pawn generation call; found " + calls.Count);
            calls[0].opcode = OpCodes.Call;
            calls[0].operand = PreviewPawn;
            return codes;
        }
        internal static void Begin(ThingDef __0, out Scope __state)
        {
            __state = default(Scope);
            if (!MP.IsInMultiplayer) return;
            bool previous = (bool)localIdsOverride.GetValue(null);
            // Stable seed gives repeatable local previews without advancing simulation RNG.
            int seed = 5381;
            unchecked { foreach (char c in __0?.defName ?? "NiceBillPreview") seed = seed * 33 ^ c; }
            Rand.PushState(seed);
            try { localIdsOverride.SetValue(null, true); }
            catch { Rand.PopState(); throw; }
            depth++;
            __state = new Scope { Active = true, PreviousOverride = previous };
        }
        internal static void End(ref Scope __state)
        {
            if (!__state.Active) return;
            __state.Active = false;
            depth--;
            try { localIdsOverride.SetValue(null, __state.PreviousOverride); }
            finally { Rand.PopState(); }
        }
        internal static Pawn GeneratePreviewPawn(PawnGenerationRequest request)
        {
            if (depth > 0)
            {
                request.ForceGenerateNewPawn = true;
                request.CanGeneratePawnRelations = false;
                request.Inhabitant = false;
                request.ForceRedressWorldPawnIfFormerColonist = false;
                request.Faction = null;
                request.FixedIdeo = null;
                request.ForceNoIdeo = true;
            }
            return PawnGenerator.GeneratePawn(request);
        }
        internal static bool AllowScenarioNotification() => depth == 0;
    }
}
