using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;
using Verse.AI;
using MP = Multiplayer.Client.Multiplayer;

namespace PerformanceOptimizerMultiplayerFix;

public static class MovementOptimization
{
    private struct Frame { public Pawn Pawn; public IntVec3 Position; public Map Map; public float Speed; public bool Diagonal, HasSpeed; }
    [ThreadStatic] private static Frame[] stack;
    [ThreadStatic] private static int depth, suppressed;
    private const int MaxDepth = 32;

    public static void Begin(Pawn pawn, out int __state)
    {
        __state = 0;
        if (MP.Client == null || MP.InInterface || OptimizationControls.Current?.movement != true || pawn == null)
        {
            // A nested calculation with reuse disabled must not read or populate
            // its caller's active frame.
            if (depth > 0 || suppressed > 0) { suppressed++; __state = -1; }
            return;
        }
        if (suppressed != 0 || depth >= MaxDepth) { suppressed++; __state = -1; return; }
        stack ??= new Frame[MaxDepth];
        stack[depth++] = new Frame { Pawn = pawn, Position = pawn.Position, Map = pawn.Map };
        __state = depth;
    }
    public static Exception End(Exception __exception, int __state)
    {
        if (__state == -1) { if (suppressed > 0) suppressed--; }
        else if (__state > 0)
        {
            if (depth == __state) { stack[--depth] = default; }
            else { Array.Clear(stack, 0, depth); depth = 0; suppressed = 0; }
        }
        return __exception;
    }
    private static float Capture(Pawn pawn, bool diagonal)
    {
        float result = diagonal ? pawn.TicksPerMoveDiagonal : pawn.TicksPerMoveCardinal;
        if (depth > 0 && suppressed == 0)
        {
            ref var frame = ref stack[depth - 1];
            if (!frame.HasSpeed && ReferenceEquals(frame.Pawn, pawn))
            {
                frame.Speed = result; frame.Diagonal = diagonal; frame.HasSpeed = true;
            }
        }
        return result;
    }
    public static float CaptureCardinal(Pawn pawn) => Capture(pawn, false);
    public static float CaptureDiagonal(Pawn pawn) => Capture(pawn, true);
    public static float Cardinal(Pawn pawn) => Reuse(pawn, false);
    public static float Diagonal(Pawn pawn) => Reuse(pawn, true);
    private static float Reuse(Pawn pawn, bool diagonal)
    {
        if (depth > 0 && suppressed == 0)
        {
            ref var frame = ref stack[depth - 1];
            if (frame.HasSpeed && ReferenceEquals(frame.Pawn, pawn) && frame.Diagonal == diagonal &&
                frame.Position == pawn.Position && ReferenceEquals(frame.Map, pawn.Map)) return frame.Speed;
        }
        return diagonal ? pawn.TicksPerMoveDiagonal : pawn.TicksPerMoveCardinal;
    }
    public static IEnumerable<CodeInstruction> TranspileVef(IEnumerable<CodeInstruction> instructions)
    {
        var codes = instructions.ToList();
        var cardinal = AccessTools.PropertyGetter(typeof(Pawn), nameof(Pawn.TicksPerMoveCardinal));
        var diagonal = AccessTools.PropertyGetter(typeof(Pawn), nameof(Pawn.TicksPerMoveDiagonal));
        int c = 0, d = 0;
        foreach (var code in codes)
        {
            if (code.Calls(cardinal)) { code.opcode = OpCodes.Call; code.operand = AccessTools.Method(typeof(MovementOptimization), nameof(Cardinal)); c++; }
            else if (code.Calls(diagonal)) { code.opcode = OpCodes.Call; code.operand = AccessTools.Method(typeof(MovementOptimization), nameof(Diagonal)); d++; }
        }
        if (c != 2 || d != 2) throw new InvalidOperationException("VEF floating movement code changed; refusing unsafe reuse.");
        return codes;
    }
    public static IEnumerable<CodeInstruction> TranspileCost(IEnumerable<CodeInstruction> instructions)
    {
        var codes = instructions.ToList();
        var cardinal = AccessTools.PropertyGetter(typeof(Pawn), nameof(Pawn.TicksPerMoveCardinal));
        var diagonal = AccessTools.PropertyGetter(typeof(Pawn), nameof(Pawn.TicksPerMoveDiagonal));
        int c = 0, d = 0;
        foreach (var code in codes)
        {
            if (code.Calls(cardinal)) { code.opcode = OpCodes.Call; code.operand = AccessTools.Method(typeof(MovementOptimization), nameof(CaptureCardinal)); c++; }
            else if (code.Calls(diagonal)) { code.opcode = OpCodes.Call; code.operand = AccessTools.Method(typeof(MovementOptimization), nameof(CaptureDiagonal)); d++; }
        }
        if (c != 1 || d != 1) throw new InvalidOperationException("Movement cost speed reads changed; refusing unsafe reuse.");
        return codes;
    }
    public static void Marker() { }
    public static void Install()
    {
        var type = AccessTools.TypeByName("VEF.AnimalBehaviours.VanillaExpandedFramework_Pawn_PathFollower_CostToMoveIntoCell_Patch");
        if (type == null) return;
        var h = new Harmony("angelajfisher.performanceoptimizer.movement");
        try
        {
            var vef = AccessTools.DeclaredMethod(type, "DisablePathCostForFloatingCreatures", new[] { typeof(Pawn), typeof(IntVec3), typeof(float).MakeByRefType() })
                ?? throw new MissingMethodException("VEF floating movement postfix changed");
            var cost = AccessTools.DeclaredMethod(typeof(Pawn_PathFollower), "CostToMoveIntoCell", new[] { typeof(Pawn), typeof(IntVec3) });
            if (cost == null) throw new MissingMethodException("Movement method changed");
            var patches = Harmony.GetPatchInfo(cost);
            if (patches != null && patches.Prefixes.Any(p => p.owner != "rwmt.Multiplayer.render-profile"))
                throw new InvalidOperationException("An additional movement-cost prefix makes reuse unsafe.");
            if (patches != null && patches.Postfixes.Any(p => p.owner != "rwmt.Multiplayer.render-profile" &&
                p.PatchMethod.DeclaringType?.FullName != type.FullName &&
                p.PatchMethod.DeclaringType?.FullName != "SyrDoorMats.CostToMoveIntoCellPatch"))
                throw new InvalidOperationException("An unrecognized movement-cost postfix makes reuse unsafe.");
            if (patches != null && patches.Transpilers.Any(p => p.PatchMethod.DeclaringType?.FullName != "VEF.Hediffs.PhasingPatches"))
                throw new InvalidOperationException("An unrecognized movement-cost transpiler makes reuse unsafe.");
            // Scope includes VEF's postfix. Rebuild the caller after patching VEF
            // so Mono cannot retain an inlined copy of its original method.
            h.Patch(cost, prefix: new HarmonyMethod(typeof(MovementOptimization), nameof(Begin)) { priority = Priority.First },
                transpiler: new HarmonyMethod(typeof(MovementOptimization), nameof(TranspileCost)),
                finalizer: new HarmonyMethod(typeof(MovementOptimization), nameof(End)) { priority = Priority.Last });
            h.Patch(vef, transpiler: new HarmonyMethod(typeof(MovementOptimization), nameof(TranspileVef)));
            h.Patch(cost, postfix: new HarmonyMethod(typeof(MovementOptimization), nameof(Marker)));
            Log.Message("[PO Multiplayer Compatibility] Scoped floating-animal speed reuse installed.");
        }
        catch (Exception e) { h.UnpatchAll(h.Id); Log.Error("[PO Multiplayer Compatibility] Floating movement optimization unavailable: " + e); }
    }
}
