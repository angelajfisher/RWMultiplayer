using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Multiplayer.Client;
using Multiplayer.Common;
using Verse;

namespace PerformanceOptimizerMultiplayerFix;

// This must be installed before MP Compatibility constructs its optimizer
// integration. Only its ambiguous autosave lookup is changed.
public static class InitCompatibilityRepair
{
    const string TargetName = "Multiplayer.Client.Autosaving:SaveGameToFile_Overwrite";
    public static void Install()
    {
        var type = AccessTools.TypeByName("Multiplayer.Compat.PerformanceOptimizer");
        if (type == null) return;
        try
        {
            if (AccessTools.Field(type, "refreshCache")?.GetValue(null) != null)
            {
                Log.Error("[PO Multiplayer Compatibility] Load this mod before Multiplayer Compatibility; its optimizer integration has already started.");
                return;
            }
            var ctor = AccessTools.Constructor(type, new[] { typeof(ModContentPack) })
                ?? throw new MissingMethodException(type.FullName, ".ctor(ModContentPack)");
            new Harmony("angelajfisher.performanceoptimizer.init").Patch(ctor,
                transpiler: new HarmonyMethod(typeof(InitCompatibilityRepair), nameof(Transpile)));
            Log.Message("[PO Multiplayer Compatibility] Installed Multiplayer Compatibility autosave-overload repair.");
        }
        catch (Exception e) { Log.Error("[PO Multiplayer Compatibility] Could not repair Multiplayer Compatibility initialization: " + e); }
    }

    public static MethodInfo Resolve(string name, Type[] parameters, Type[] generics)
    {
        if (name == TargetName && parameters == null && generics == null)
            return AccessTools.DeclaredMethod(typeof(Autosaving), nameof(Autosaving.SaveGameToFile_Overwrite),
                new[] { typeof(string), typeof(GameDataSnapshot) });
        return AccessTools.DeclaredMethod(name, parameters, generics);
    }

    public static IEnumerable<CodeInstruction> Transpile(IEnumerable<CodeInstruction> instructions)
    {
        var source = instructions.ToList();
        var original = AccessTools.Method(typeof(AccessTools), nameof(AccessTools.DeclaredMethod),
            new[] { typeof(string), typeof(Type[]), typeof(Type[]) });
        var replacement = AccessTools.Method(typeof(InitCompatibilityRepair), nameof(Resolve));
        bool foundName = source.Any(x => x.opcode == OpCodes.Ldstr && Equals(x.operand, TargetName));
        int replaced = 0;
        foreach (var instruction in source)
        {
            if (instruction.Calls(original)) { instruction.operand = replacement; replaced++; }
        }
        if (!foundName || replaced == 0) throw new InvalidOperationException("MP Compatibility optimizer constructor has changed; refusing an unverified patch.");
        return source;
    }
}
