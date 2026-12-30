using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Multiplayer.Client;
using RimWorld;
using Verse;
using MP = Multiplayer.API.MP;

namespace MultifactionCompat;

// Tech Advancing mutates FactionDef.techLevel, but multiple colonies share that Def.
// Research Reinvented must use the researcher's colony's research, not the last
// local colony whose Tech Advancing hook happened to update the shared Def.
internal static class TechAdvancingFactionResearchPatch
{
    private static Type config, manager;
    private static FieldInfo aField, bField, thresholdField, ignoreTab, ignorePrints, ignoreUndefined, needColonists, originalCache, progressField, knowledgeField;
    private static PropertyInfo baseConfig;
    private static readonly Dictionary<ResearchManager, CacheEntry> cache = new();
    private sealed class CacheEntry { internal (int, int, int, int, bool, bool, bool) Key; internal TechLevel Level; }
    private static bool warned;
    private struct ProgressState { internal bool Valid, Before; }

    internal static void Install(string harmonyId)
    {
        var h = new Harmony(harmonyId + ".techadvancingresearch");
        try
        {
            var opportunity = AccessTools.TypeByName("PeteTimesSix.ResearchReinvented.Opportunities.ResearchOpportunity");
            var tech = AccessTools.TypeByName("TechAdvancing.TA_ReplaceResearchProjectDef");
            config = AccessTools.TypeByName("TechAdvancing.TechAdvancing_Config_Tab");
            manager = AccessTools.TypeByName("TechAdvancing.TA_ResearchManager");
            if (opportunity == null || tech == null || config == null || manager == null) return;
            aField = AccessTools.Field(config, "conditionvalue_A"); bField = AccessTools.Field(config, "conditionvalue_B");
            thresholdField = AccessTools.Field(config, "conditionvalue_B_s"); ignoreTab = AccessTools.Field(config, "b_configCheckboxIgnoreNonMainTreeTechs");
            ignorePrints = AccessTools.Field(config, "b_configCheckboxIgnoreResearchNeedingTechprints"); ignoreUndefined = AccessTools.Field(config, "b_configCheckboxIgnoreTechlevelUndefined");
            needColonists = AccessTools.Field(config, "b_configCheckboxNeedTechColonists"); baseConfig = AccessTools.Property(config, "BaseTechlvlCfg");
            progressField = AccessTools.Field(typeof(ResearchManager), "progress"); knowledgeField = AccessTools.Field(typeof(ResearchManager), "anomalyKnowledge");
            originalCache = AccessTools.Field(manager, "originalTechlevelCache");
            if (new[] {aField,bField,thresholdField,ignoreTab,ignorePrints,ignoreUndefined,needColonists,originalCache,progressField,knowledgeField}.Any(x => x == null) || baseConfig == null)
                throw new MissingFieldException("Unsupported Tech Advancing configuration fields");
            var performed = AccessTools.DeclaredMethod(opportunity, "ResearchPerformed");
            if (performed == null) throw new MissingMethodException("ResearchOpportunity.ResearchPerformed");
            h.Patch(performed, transpiler:new HarmonyMethod(typeof(TechAdvancingFactionResearchPatch), nameof(Transpile)));
            foreach (var name in new[] {"FinishProject", "ResetAllProgress", "DebugSetAllProjectsFinished", "ReapplyAllMods"})
            {
                var method = AccessTools.DeclaredMethod(typeof(ResearchManager), name);
                if (method == null) throw new MissingMethodException("ResearchManager." + name);
                h.Patch(method, prefix:new HarmonyMethod(typeof(TechAdvancingFactionResearchPatch), nameof(Invalidate)));
            }
            foreach (var change in new[] {
                AccessTools.DeclaredMethod(typeof(ResearchManager), "AddProgress", new[] { typeof(ResearchProjectDef), typeof(float), typeof(Pawn) }),
                AccessTools.DeclaredMethod(typeof(ResearchManager), "ApplyKnowledge", new[] { typeof(ResearchProjectDef), typeof(float), typeof(float).MakeByRefType() }) })
            {
                if (change == null) throw new MissingMethodException("ResearchManager progress update");
                h.Patch(change, prefix:new HarmonyMethod(typeof(TechAdvancingFactionResearchPatch), nameof(BeforeProgress)),
                    postfix:new HarmonyMethod(typeof(TechAdvancingFactionResearchPatch), nameof(AfterProgress)));
            }
            Log.Message("[MP Multifaction Compat] Research Reinvented uses each researcher's faction research for Tech Advancing costs.");
        }
        catch (Exception e) { h.UnpatchAll(h.Id); Log.Error("[MP Multifaction Compat] TECH ADVANCING FACTION RESEARCH PATCH FAILED (rolled back): " + e); }
    }

    private static IEnumerable<CodeInstruction> Transpile(IEnumerable<CodeInstruction> input)
    {
        var field = AccessTools.Field(typeof(FactionDef), "techLevel"); var replacement = AccessTools.Method(typeof(TechAdvancingFactionResearchPatch), nameof(LevelForResearch));
        var result = new List<CodeInstruction>(); int found = 0;
        foreach (var code in input)
        {
            if (code.opcode == OpCodes.Ldfld && Equals(code.operand, field))
            {
                var load = new CodeInstruction(OpCodes.Ldarg_2); load.MoveLabelsFrom(code); result.Add(load);
                result.Add(new CodeInstruction(OpCodes.Call, replacement)); found++;
            }
            else result.Add(code);
        }
        if (found != 1) throw new InvalidOperationException("Expected one research faction tech-level read; found " + found);
        return result;
    }
    private static void Invalidate() => cache.Clear();
    private static void BeforeProgress(ResearchManager __instance, ResearchProjectDef __0, out ProgressState __state)
    {
        __state = default;
        if (!MP.IsInMultiplayer || __instance == null || __0 == null || !cache.ContainsKey(__instance)) return;
        try { __state = new ProgressState { Valid=true, Before=Finished(__instance, __0) }; } catch { cache.Clear(); }
    }
    private static void AfterProgress(ResearchManager __instance, ResearchProjectDef __0, ProgressState __state)
    {
        if (!__state.Valid) return;
        try { if (__state.Before != Finished(__instance, __0)) cache.Remove(__instance); } catch { cache.Clear(); }
    }
    private static bool Finished(ResearchManager research, ResearchProjectDef project)
    {
        var progress = (Dictionary<ResearchProjectDef, float>)progressField.GetValue(research);
        var knowledge = (Dictionary<ResearchProjectDef, float>)knowledgeField.GetValue(research);
        float amount = 0f;
        if (project.baseCost > 0f) progress?.TryGetValue(project, out amount);
        else if (ModsConfig.AnomalyActive && project.knowledgeCost > 0f) knowledge?.TryGetValue(project, out amount);
        return amount >= project.Cost;
    }
    private static TechLevel LevelForResearch(FactionDef def, Pawn researcher)
    {
        if (!MP.IsInMultiplayer || !QuestOwnership.Enabled || researcher?.Faction is not Faction faction || !QuestOwnership.IsColonyFaction(faction)) return def.techLevel;
        var data = Multiplayer.Client.Multiplayer.game?.worldComp?.factionData;
        if (data == null || !data.TryGetValue(faction.loadID, out var own) || own.researchManager == null) return def.techLevel;
        try
        {
            // Tech Advancing's high-tech-colonist rule reads a separate global pawn cache.
            // Leave that configuration alone until it has its own per-faction repair.
            if ((bool)needColonists.GetValue(null)) { Warn("high-tech-colonist rule is enabled"); return def.techLevel; }
            int mode = (int)baseConfig.GetValue(null); int baseline;
            if (mode == 0) baseline = 2;
            else if (mode != 1) baseline = 4;
            else if (!TryOriginalLevel(faction, out baseline)) { Warn("original faction tech level is unavailable"); return def.techLevel; }
            int a = (int)aField.GetValue(null), b = (int)bField.GetValue(null), threshold = (int)thresholdField.GetValue(null);
            bool tab = (bool)ignoreTab.GetValue(null), prints = (bool)ignorePrints.GetValue(null), undefined = (bool)ignoreUndefined.GetValue(null);
            var key = (baseline, a, b, threshold, tab, prints, undefined);
            var research = own.researchManager;
            if (cache.TryGetValue(research, out var prior) && prior.Key == key) return prior.Level;
            int[] totals = new int[8], finished = new int[8];
            foreach (var project in DefDatabase<ResearchProjectDef>.AllDefsListForReading)
            {
                if (project.tags != null && project.tags.Any(t => t.defName == "ta-ignore")) continue;
                if (tab && project.tab != ResearchTabDefOf.Main) continue;
                int level = (int)project.techLevel;
                if (undefined && level == 0) continue;
                if (prints && HasTechprints(project, new HashSet<ResearchProjectDef>())) continue;
                if (level < 0 || level >= totals.Length) throw new InvalidOperationException("Unsupported research tech level " + level);
                totals[level]++;
                if (Finished(research, project)) finished[level]++;
            }
            var answer = (TechLevel)ResearchTechRules.Level(totals, finished, baseline, a, b, threshold);
            cache[research] = new CacheEntry { Key=key, Level=answer }; return answer;
        }
        catch (Exception ex) { Warn(ex.Message); return def.techLevel; }
    }
    private static bool TryOriginalLevel(Faction faction, out int value)
    {
        value = 0; if (originalCache.GetValue(null) is not IDictionary originals) return false;
        // Factions with the same Def start from the same original Def value.
        foreach (var candidate in Find.FactionManager.AllFactionsListForReading.OrderBy(f => f.loadID))
            if (candidate.def == faction.def && candidate.Name != null && originals.Contains(candidate.Name))
            { value = (int)(TechLevel)originals[candidate.Name]; return value > 0; }
        return false;
    }
    private static bool HasTechprints(ResearchProjectDef p, HashSet<ResearchProjectDef> seen)
    {
        if (p == null || !seen.Add(p)) return false;
        if (p.techprintCount > 0) return true;
        return (p.prerequisites != null && p.prerequisites.Any(x => HasTechprints(x, seen))) ||
               (p.hiddenPrerequisites != null && p.hiddenPrerequisites.Any(x => HasTechprints(x, seen)));
    }
    private static void Warn(string reason) { if (!warned) { warned = true; Log.Warning("[MP Multifaction Compat] Cannot apply faction research tech level: " + reason); } }
}
