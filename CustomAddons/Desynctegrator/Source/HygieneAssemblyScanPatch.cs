using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace Desynctegrator
{
    // Dubs Bad Hygiene's map setup looks for Dubs Skylight with Assembly.GetName(),
    // which throws if any loaded assembly has a name .NET reads as a bad culture.
    // That aborts the rest of FinalizeInit (water areas and grids) on whichever
    // peer has such an assembly. FullName gives the same answer without parsing.
    internal static class HygieneAssemblyScanPatch
    {
        internal static void Install(Harmony harmony)
        {
            var type = AccessTools.TypeByName("DubsBadHygiene.MapComponent_Hygiene");
            if (type == null)
            {
                Log.Message("[Desynctegrator] Dubs Bad Hygiene absent; setup scan patch inactive.");
                return;
            }
            var lambda = type.GetNestedTypes(BindingFlags.NonPublic)
                .SelectMany(AccessTools.GetDeclaredMethods)
                .SingleOrDefault(m => m.Name.StartsWith("<FinalizeInit>") && m.ReturnType == typeof(bool) &&
                    m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(Assembly));
            if (lambda == null)
                throw new InvalidOperationException("Unsupported Dubs Bad Hygiene setup scan.");
            harmony.Patch(lambda, prefix: new HarmonyMethod(typeof(HygieneAssemblyScanPatch), nameof(Prefix)));
            Log.Message("[Desynctegrator] Dubs Bad Hygiene map setup tolerates unparseable assembly names.");
        }

        internal static bool Prefix(Assembly __0, ref bool __result)
        {
            __result = __0.FullName?.StartsWith("Dubs Skylight,", StringComparison.Ordinal) == true;
            return false;
        }
    }
}
