using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace UpstreamCompatBridge;

// Animals Logic's own JobDriver_PlayWithAnimal tick callback doesn't check whether the
// target animal has vanished before using it, risking a null reference. This is a bug
// in Animals Logic's own code, not a structural mismatch with Multiplayer, so it's
// expected to resolve on its own if Animals Logic ships a fix - bridge-category.
internal static class AnimalPlayNullPatch
{
    internal static bool RequiresUpstreamFix { get; private set; }

    static readonly MethodInfo Position = AccessTools.PropertyGetter(typeof(Thing), nameof(Thing.Position));
    static readonly MethodInfo Map = AccessTools.PropertyGetter(typeof(Thing), nameof(Thing.Map));
    static readonly MethodInfo Icon = AccessTools.Method(typeof(FleckMaker), nameof(FleckMaker.ThrowMetaIcon),
        new[] { typeof(IntVec3), typeof(Verse.Map), typeof(FleckDef), typeof(float) });
    static readonly MethodInfo SafePositionMethod = AccessTools.Method(typeof(AnimalPlayNullPatch), nameof(SafePosition));
    static readonly MethodInfo SafeMapMethod = AccessTools.Method(typeof(AnimalPlayNullPatch), nameof(SafeMap));
    static readonly MethodInfo SafeIconMethod = AccessTools.Method(typeof(AnimalPlayNullPatch), nameof(SafeIcon));

    internal static void InstallIfNeeded()
    {
        var type = AccessTools.TypeByName("AnimalsLogic.Recreation.JobDriver_PlayWithAnimal");
        if (type == null) return;
        // Animals Logic 1.7 inserted another callback before the tick action.
        // Select the known void(int) callback for either game version; the
        // transpiler below verifies that it contains the exact heart effect.
        var tickArgs = new[] { typeof(int) };
        var method = AccessTools.DeclaredMethod(type, "<MakeNewToils>b__9_4", tickArgs)
            ?? AccessTools.DeclaredMethod(type, "<MakeNewToils>b__9_3", tickArgs);
        if (method == null || method.ReturnType != typeof(void) || Position == null || Map == null || Icon == null)
            return;

        RequiresUpstreamFix = true;
        var harmony = new Harmony("angelajfisher.upstreamcompatbridge.animalplay");
        try
        {
            harmony.Patch(method,
                prefix: new HarmonyMethod(typeof(AnimalPlayNullPatch), nameof(BeforeTick)),
                transpiler: new HarmonyMethod(typeof(AnimalPlayNullPatch), nameof(Transpiler)));
            Log.Message("[Upstream Compat Bridge] Animals Logic play-with-animal heart effect tolerates a vanished animal target.");
        }
        catch (Exception e)
        {
            harmony.UnpatchAll(harmony.Id);
            Log.Error("[Upstream Compat Bridge] Animals Logic play-with-animal patch failed and was rolled back: " + e);
        }
    }

    internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var codes = instructions.ToList();
        int positions = 0, maps = 0, icons = 0;
        foreach (var code in codes)
        {
            if (code.opcode != OpCodes.Call && code.opcode != OpCodes.Callvirt) continue;
            if (Equals(code.operand, Position)) { code.opcode = OpCodes.Call; code.operand = SafePositionMethod; positions++; }
            else if (Equals(code.operand, Map)) { code.opcode = OpCodes.Call; code.operand = SafeMapMethod; maps++; }
            else if (Equals(code.operand, Icon)) { code.opcode = OpCodes.Call; code.operand = SafeIconMethod; icons++; }
        }
        if (positions != 1 || maps != 1 || icons != 1)
            throw new InvalidOperationException("Expected one Animals Logic heart-effect position, map and icon call; found " + positions + "/" + maps + "/" + icons);
        return codes;
    }

    internal static bool BeforeTick(Verse.AI.JobDriver __instance)
    {
        // Fail conditions normally end this job once target B disappears.
        // Skip this tick's action if the target vanished before it began.
        return __instance?.job?.GetTarget(Verse.AI.TargetIndex.B).Thing is Pawn;
    }

    internal static IntVec3 SafePosition(Thing animal) => animal == null ? IntVec3.Invalid : animal.Position;
    internal static Verse.Map SafeMap(Thing animal) => animal?.Map;
    internal static void SafeIcon(IntVec3 position, Verse.Map map, FleckDef def, float scale)
    {
        if (map != null && position.IsValid) FleckMaker.ThrowMetaIcon(position, map, def, scale);
    }
}
