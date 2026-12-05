using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace UpstreamCompatBridge;

// The 1.6 assistant patch asks Harmony to bind Gene where 1.7 supplies GeneDef.
// Substitute only that specific patch method before Harmony processes its class.
internal static class GeneAssistantCompatibility
{
    private const string PatchClassName = "RandomsGeneAssistant.PatchGeneBackgroundColor";
    private static readonly FieldInfo ContainerType = AccessTools.Field(typeof(PatchClassProcessor), "containerType");
    private static readonly FieldInfo PatchMethods = AccessTools.Field(typeof(PatchClassProcessor), "patchMethods");
    private static FieldInfo patchInfo;
    private static PropertyInfo ignoredGenes, red, yellow, green, gray;
    internal static bool RequiresUpstreamFix { get; private set; }

    internal static void InstallIfNeeded()
    {
        var patchClass = AccessTools.TypeByName(PatchClassName);
        if (patchClass == null) return;
        var oldPatch = AccessTools.Method(patchClass, "DrawGeneBasics_Prefix");
        var target = AccessTools.Method(typeof(GeneUIUtility), "DrawGeneBasics");
        if (oldPatch == null || target == null) return;
        var oldArgs = oldPatch.GetParameters();
        var targetArgs = target.GetParameters();
        if (oldArgs.Length == 0 || targetArgs.Length == 0 || oldArgs[0].ParameterType != typeof(Gene) || targetArgs[0].ParameterType != typeof(GeneDef)) return;

        RequiresUpstreamFix = true;
        var settings = AccessTools.TypeByName("RandomsGeneAssistant.SettingsRef");
        if (settings == null)
        {
            Log.Warning("[Upstream Compat Bridge] Gene Assistant compatibility could not find its settings.");
            return;
        }
        ignoredGenes = AccessTools.Property(settings, "ignoredGenes");
        red = AccessTools.Property(settings, "red");
        yellow = AccessTools.Property(settings, "yellow");
        green = AccessTools.Property(settings, "green");
        gray = AccessTools.Property(settings, "gray");
        var attributePatch = typeof(PatchClassProcessor).Assembly.GetType("HarmonyLib.AttributePatch");
        patchInfo = AccessTools.Field(attributePatch, "info");
        if (ContainerType == null || PatchMethods == null || patchInfo == null || ignoredGenes == null || red == null || yellow == null || green == null || gray == null)
        {
            Log.Warning("[Upstream Compat Bridge] Gene Assistant compatibility could not be installed: expected metadata was not found.");
            return;
        }
        new Harmony("angelajfisher.temporary-geneassistant-compat").Patch(
            AccessTools.Method(typeof(PatchClassProcessor), "Patch"),
            prefix: new HarmonyMethod(typeof(GeneAssistantCompatibility), nameof(BeforePatchClass)));
    }

    private static void BeforePatchClass(PatchClassProcessor __instance)
    {
        if (ContainerType.GetValue(__instance) is not Type container || container.FullName != PatchClassName) return;
        if (PatchMethods.GetValue(__instance) is not IList methods) return;
        foreach (object entry in methods)
        {
            if (patchInfo.GetValue(entry) is not HarmonyMethod info || info.method?.Name != "DrawGeneBasics_Prefix") continue;
            var args = info.method.GetParameters();
            if (args.Length == 0 || args[0].ParameterType != typeof(Gene)) continue;
            info.method = AccessTools.Method(typeof(GeneAssistantCompatibility), nameof(DrawGeneBasicsPrefix));
            Log.Message("[Upstream Compat Bridge] Adapted Gene Assistant's gene-background patch for RimWorld 1.7.");
        }
    }

    private static void DrawGeneBasicsPrefix(GeneDef gene, Rect geneRect, ref bool doBackground)
    {
        if (!doBackground || gene == null) return;
        var map = Find.CurrentMap;
        if (map == null || !map.IsPlayerHome) return;
        List<Thing> banks = map.listerThings.ThingsMatching(ThingRequest.ForGroup(ThingRequestGroup.GenepackHolder));
        if (banks == null || banks.Count == 0) return;
        var ignored = ignoredGenes.GetValue(null) as HashSet<GeneDef>;
        int quality = ignored != null && ignored.Contains(gene) ? -1 : 0;
        if (quality != -1)
            foreach (var bank in banks)
            {
                var comp = bank.TryGetComp<CompGenepackContainer>();
                if (comp?.ContainedGenepacks == null) continue;
                foreach (var pack in comp.ContainedGenepacks)
                {
                    var genes = pack.GeneSet.GenesListForReading;
                    if (!genes.Contains(gene)) continue;
                    quality = genes.Count == 1 ? 2 : 1;
                    if (quality == 2) break;
                }
                if (quality == 2) break;
            }
        var property = quality == -1 ? gray : quality == 2 ? green : quality == 1 ? yellow : red;
        if (property.GetValue(null) is not Color color) return;
        GUI.BeginGroup(geneRect);
        var rect = geneRect.AtZero();
        Widgets.DrawBoxSolid(rect, color);
        GUI.color = new Color(1f, 1f, 1f, 0.05f);
        Widgets.DrawBox(rect);
        GUI.color = Color.white;
        GUI.EndGroup();
        doBackground = false;
    }
}
