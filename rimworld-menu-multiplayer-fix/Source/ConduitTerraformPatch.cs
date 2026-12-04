using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MenuMultiplayerFix
{
    // Precomputed definition pairs: no reflection, scans, RNG or allocation in hot hooks.
    internal static class ConduitTerraformPatch
    {
        internal static readonly Dictionary<ThingDef, HashSet<ThingDef>> Compatible = new Dictionary<ThingDef, HashSet<ThingDef>>();

        internal static void Install(Harmony harmony)
        {
            Configure();
            if (Compatible.Count == 0)
            {
                Log.Message("[MenuMultiplayerFix] No compatible Fertile Fields terrain definitions; conduit patch inactive.");
                return;
            }
            harmony.Patch(AccessTools.Method(typeof(GenConstruct), nameof(GenConstruct.BlocksConstruction)),
                postfix: new HarmonyMethod(typeof(ConduitTerraformPatch), nameof(BlocksAfter)));
            harmony.Patch(AccessTools.Method(typeof(GenSpawn), nameof(GenSpawn.SpawningWipes)),
                postfix: new HarmonyMethod(typeof(ConduitTerraformPatch), nameof(WipesAfter)));
            foreach (string name in new[] { "Register", "DeRegister" })
                harmony.Patch(AccessTools.Method(typeof(EdificeGrid), name),
                    prefix: new HarmonyMethod(typeof(ConduitTerraformPatch), nameof(GridBefore)));
            Log.Message("[MenuMultiplayerFix] Conduit protection enabled for " + Compatible.Count + " terraforming/blueprint/frame definitions.");
        }

        internal static void Configure()
        {
            Compatible.Clear();
            foreach (ThingDef terraform in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (terraform.modContentPack?.PackageId != "jamaicancastle.rf.fertilefields"
                    || terraform.thingClass?.FullName != "RFF_Code.Building_Terraform"
                    || terraform.size.x != 1 || terraform.size.z != 1) continue;
                var extension = terraform.modExtensions?.FirstOrDefault(e => e.GetType().FullName == "RFF_Code.Terraformer");
                if (extension == null) continue;
                var resultField = AccessTools.Field(extension.GetType(), "result");
                var thingField = AccessTools.Field(extension.GetType(), "thingResult");
                if (resultField == null || thingField == null || thingField.GetValue(extension) != null) continue;
                var terrain = resultField.GetValue(extension) as TerrainDef;
                // Granite_Rough is a dynamic RockAt lookup, not necessarily the actual output.
                if (terrain == null || terrain.IsWater || terrain.passability == Traversability.Impassable
                    || terrain.defName == "Granite_Rough") continue;
                var conduits = new HashSet<ThingDef>(DefDatabase<ThingDef>.AllDefsListForReading.Where(d =>
                    d.building?.isPowerConduit == true && !d.IsBlueprint && !d.IsFrame
                    && d.size.x == 1 && d.size.z == 1
                    && (d.terrainAffordanceNeeded == null || terrain.affordances?.Contains(d.terrainAffordanceNeeded) == true)));
                if (conduits.Count == 0) continue;
                Compatible[terraform] = conduits;
                if (terraform.frameDef != null) Compatible[terraform.frameDef] = conduits;
                if (terraform.blueprintDef != null) Compatible[terraform.blueprintDef] = conduits;
            }
        }

        internal static bool Preserves(BuildableDef terraform, BuildableDef existing)
        {
            return terraform is ThingDef t && existing is ThingDef c
                && Compatible.TryGetValue(t, out var conduits) && conduits.Contains(c);
        }
        internal static void BlocksAfter(Thing __0, Thing __1, ref bool __result)
        { if (__result && Preserves(__0?.def, __1?.def)) __result = false; }
        internal static void WipesAfter(BuildableDef __0, BuildableDef __1, ref bool __result)
        { if (__result && Preserves(__0, __1)) __result = false; }
        // EdificeGrid has one slot per cell. A temporary terraforming building must
        // neither overwrite the existing conduit nor clear its slot when despawning.
        // Using the grid (not Thing.Map) also works before SpawnSetup assigns a map.
        internal static bool GridBefore(EdificeGrid __instance, Building __0)
        {
            if (__0 == null || !Compatible.ContainsKey(__0.def)) return true;
            Building existing = __instance[__0.Position];
            return existing == null || !Preserves(__0.def, existing.def);
        }
    }
}
