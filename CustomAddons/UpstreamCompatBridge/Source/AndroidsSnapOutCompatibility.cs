using System;
using HarmonyLib;
using Verse;

namespace UpstreamCompatBridge;

// Vanilla Races Expanded - Androids registers two of its mental states with Snap Out by reflecting
// SnapOut.SnapCheck.incompatDef. Snap Out 1.7 replaced that list with IsBuiltInIncompatible, so
// VREAndroids.ModCompatibility's static constructor throws a NullReferenceException. The type then
// stays permanently broken: every Hediff add on a generated pawn (implants, tech hediffs) throws,
// which aborts quest pawn generation (wanderer joins, quest helpers) and leaves no pawn.
// Swallow that exception, finish the constructor's remaining step, and apply the intended
// exclusion through Snap Out's current hook.
internal static class AndroidsSnapOutCompatibility
{
    private static readonly string[] ExcludedDefNames = { "VREA_Reformatting", "VREA_SolarFlared" };
    internal static bool RequiresUpstreamFix { get; private set; }

    internal static void InstallIfNeeded()
    {
        var compat = AccessTools.TypeByName("VREAndroids.ModCompatibility");
        var snapCheck = AccessTools.TypeByName("SnapOut.SnapCheck");
        if (compat == null || snapCheck == null) return;
        if (AccessTools.Field(snapCheck, "incompatDef") != null) return; // old Snap Out: upstream code works

        var cctor = compat.TypeInitializer;
        if (cctor == null) return;
        RequiresUpstreamFix = true;
        var harmony = new Harmony("angelajfisher.temporary-androids-snapout-compat");
        harmony.Patch(cctor, finalizer: new HarmonyMethod(typeof(AndroidsSnapOutCompatibility), nameof(ConstructorFinalizer)));

        var builtIn = AccessTools.Method(snapCheck, "IsBuiltInIncompatible", new[] { typeof(string) });
        if (builtIn == null)
        {
            Log.Warning("[Upstream Compat Bridge] Snap Out has no IsBuiltInIncompatible; Androids' Snap Out exclusions were not restored.");
            return;
        }
        harmony.Patch(builtIn, postfix: new HarmonyMethod(typeof(AndroidsSnapOutCompatibility), nameof(IncompatiblePostfix)));
    }

    private static Exception ConstructorFinalizer(Exception __exception)
    {
        if (__exception is not NullReferenceException) return __exception;
        var compat = AccessTools.TypeByName("VREAndroids.ModCompatibility");
        // The constructor's final step, skipped by the exception.
        if (AccessTools.Field(compat, "MSE2Active")?.GetValue(null) is true)
            AccessTools.Field(compat, "ignoreSubPartsExtensionType")?.SetValue(null, AccessTools.TypeByName("MSE2.IgnoreSubParts"));
        Log.Warning("[Upstream Compat Bridge] Suppressed VREAndroids.ModCompatibility static constructor failure (Snap Out 1.7 removed SnapCheck.incompatDef).");
        return null;
    }

    private static void IncompatiblePostfix(string defName, ref bool __result)
    {
        if (__result || string.IsNullOrEmpty(defName)) return;
        foreach (string name in ExcludedDefNames)
            if (defName == name) { __result = true; return; }
    }
}
