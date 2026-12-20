using System;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace UpstreamCompatBridge;

// Multiplayer Compatibility's Vanilla Expanded Framework patch for PipeSystem's
// CompAdvancedResourceProcessor (the process-queue buildings in Vanilla Brewing/Cooking/Sushi/
// Stews Expanded, Factions Expanded - Settlers/Classical) aborts halfway through on VEF 1.7.
//
// Its `PatchAdvancedResourceProcessor` method ends with a long run of registrations. The
// failing statement is the fifth one: a Harmony prefix with a `ThingComp __instance` parameter
// on the "paste processes" gizmo's lambda. VEF 1.7 moved that lambda into a compiler-generated
// closure class (it now also captures the `processList` local), so Harmony refuses to bind
// `__instance` ("Unrelated classes cannot describe the same non-null object") and the exception
// skips EVERYTHING after it, not just the paste gizmo: sync for adding/removing/reordering
// processes, suspending them, changing target counts, ResetProcess, the copy/paste buttons in
// the ITab, and the overclock window all stay unregistered. Each of those mutates a building's
// process stack from the clicking player's UI only, which is a desync on every kitchen/brewery.
//
// Multiplayer Compatibility finds that lambda through its own `MpMethodUtil.GetLambda`. This
// answers that one lookup with a harmless ThingComp-based stand-in method, so its prefix binds
// and its whole method completes by itself, once, exactly as written. The paste gizmo is then
// covered by a prefix on the real lambda that hands the captured comp to Multiplayer
// Compatibility's own `PrePasteProcessesGizmo`. This must be installed from the Mod constructor:
// Multiplayer Compatibility runs the method from LongEventHandler.ExecuteWhenFinished, which
// only starts after every Mod constructor has finished, so the order the two mods load in
// doesn't matter. Bridge-category: expected to be resolved once Multiplayer Compatibility
// handles the closure itself.
internal static class AdvancedResourceProcessorSyncFix
{
    internal static bool RequiresUpstreamFix { get; private set; }

    const string HarmonyId = "angelajfisher.upstreamcompatbridge.advancedresourceprocessor";
    const int PasteLambdaOrdinal = 1;

    static Type compType;
    static FieldInfo closureThisField;
    static FieldInfo clipboardField;
    static Func<ThingComp, bool> prePaste;

    // Never called: it only gives Multiplayer Compatibility's prefix a method it can bind to.
    internal class PasteStandIn : ThingComp
    {
        internal void Unused() { }
    }

    internal static void InstallIfNeeded()
    {
        try
        {
            var compatType = AccessTools.TypeByName("Multiplayer.Compat.VanillaExpandedFramework");
            var util = AccessTools.TypeByName("Multiplayer.Compat.MpMethodUtil");
            compType = AccessTools.TypeByName("PipeSystem.CompAdvancedResourceProcessor");
            if (compatType == null || util == null || compType == null) return;

            var getLambda = AccessTools.Method(util, "GetLambda",
                new[] { typeof(Type), typeof(string), typeof(MethodType), typeof(Type[]), typeof(int) });
            var prePasteMethod = AccessTools.Method(compatType, "PrePasteProcessesGizmo");
            clipboardField = AccessTools.Field(compatType, "processUtilityClipboardField");
            // Only act on the exact shape that fails: Multiplayer Compatibility binding a
            // ThingComp __instance prefix to the lambda. If that handler changes, it has been updated.
            var firstParam = prePasteMethod?.GetParameters();
            if (getLambda == null || clipboardField == null || firstParam == null || firstParam.Length != 1
                || firstParam[0].ParameterType != typeof(ThingComp) || firstParam[0].Name != "__instance")
                return;

            var lambda = getLambda.Invoke(null, new object[] { compType, "CompGetGizmosExtra", MethodType.Normal, null, PasteLambdaOrdinal }) as MethodInfo;
            if (lambda == null || typeof(ThingComp).IsAssignableFrom(lambda.DeclaringType)) return;

            closureThisField = AccessTools.Field(lambda.DeclaringType, "<>4__this");
            if (closureThisField == null) return;
            prePaste = (Func<ThingComp, bool>)Delegate.CreateDelegate(typeof(Func<ThingComp, bool>), prePasteMethod);

            var harmony = new Harmony(HarmonyId);
            try
            {
                harmony.Patch(getLambda, postfix: new HarmonyMethod(typeof(AdvancedResourceProcessorSyncFix), nameof(GetLambdaPostfix)));
                harmony.Patch(lambda, prefix: new HarmonyMethod(typeof(AdvancedResourceProcessorSyncFix), nameof(PrePasteLambda)));
            }
            catch
            {
                harmony.UnpatchAll(HarmonyId);
                throw;
            }

            RequiresUpstreamFix = true;
            Log.Message("[Upstream Compat Bridge] Multiplayer Compatibility's Advanced Resource Processor patch can now complete on VEF 1.7 (process queue edits, suspend/target count, copy/paste, overclock synchronized).");
        }
        catch (Exception e)
        {
            Log.Error("[Upstream Compat Bridge] Could not install the Advanced Resource Processor sync fix: " + e);
        }
    }

    // Multiplayer Compatibility asks for exactly this lambda; give its prefix something it can bind to.
    internal static void GetLambdaPostfix(Type parentType, string parentMethod, int lambdaOrdinal, ref MethodInfo __result)
    {
        if (parentType == compType && parentMethod == "CompGetGizmosExtra" && lambdaOrdinal == PasteLambdaOrdinal
            && __result != null && !typeof(ThingComp).IsAssignableFrom(__result.DeclaringType))
            __result = AccessTools.Method(typeof(PasteStandIn), nameof(PasteStandIn.Unused));
    }

    // Runs Multiplayer Compatibility's own paste handler for the comp the closure captured.
    internal static bool PrePasteLambda(object __instance)
    {
        // If its method still didn't finish for another reason, its handler has nothing to read
        // from; run the original (unsynchronized, like before) instead of throwing.
        if (clipboardField.GetValue(null) == null) return true;
        return !(closureThisField.GetValue(__instance) is ThingComp comp) || prePaste(comp);
    }
}
