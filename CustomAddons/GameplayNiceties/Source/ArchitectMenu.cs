using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace GameplayNiceties;

// Architect menu policy: vanilla, the DLCs and Better Architect Menu keep exactly the layout they
// ship with. Only buildables that sit in a category a *mod* made up (and that Better Architect did not
// adopt by nesting it) are moved: each such mod gets its own sub-tab under "Other" (GN_Other), and a
// buildable with no identifiable owning mod goes straight into "Other". The emptied mod categories are
// hidden. Individual buildables are then promoted from there to their proper homes one by one.
//
// It runs once, after XML patches and cross-references are resolved but before defs resolve (so the new
// sub-tabs get short hashes and designators like any other category). It is a pure function of the
// loaded defs, so peers with the same mod list get the same menu.
internal static class ArchitectMenu
{
    private const string OtherDef = "GN_Other";
    private const string ModTabPrefix = "GN_Mod_";

    // Designators every build tab has; a category carrying only these has nothing of its own to show.
    private static readonly HashSet<string> TrivialSpecials = new HashSet<string>
    {
        "Designator_Cancel", "Designator_Deconstruct", "Designator_DeconstructConduit", "Designator_RemoveFoundation",
    };

    private static bool applied;
    private static ModContentPack ourPack;
    private static readonly HashSet<DesignationCategoryDef> Retired = new HashSet<DesignationCategoryDef>();

    // Better Architect Menu's nesting extension, reached by reflection so the addon works without it.
    private static Type nestedType;
    private static FieldInfo parentField;

    internal static void Install(ModContentPack pack)
    {
        ourPack = pack;
        var harmony = new Harmony("angelajfisher.gameplayniceties.architectmenu");
        try
        {
            var pre = AccessTools.Method(typeof(DefGenerator), nameof(DefGenerator.GenerateImpliedDefs_PreResolve))
                ?? throw new MissingMethodException("DefGenerator.GenerateImpliedDefs_PreResolve changed.");
            harmony.Patch(pre, postfix: new HarmonyMethod(typeof(ArchitectMenu), nameof(PreResolvePostfix)) { priority = Priority.Last });

            var cache = AccessTools.DeclaredMethod(typeof(MainTabWindow_Architect), "CacheDesPanels")
                ?? throw new MissingMethodException("MainTabWindow_Architect.CacheDesPanels changed.");
            harmony.Patch(cache, postfix: new HarmonyMethod(typeof(ArchitectMenu), nameof(CachePostfix)) { priority = Priority.Last });
        }
        catch (Exception e)
        {
            harmony.UnpatchAll(harmony.Id);
            Log.Error("[Gameplay Niceties] Architect menu patch failed and was rolled back: " + e);
        }
    }

    private static void PreResolvePostfix()
    {
        if (applied) return;
        applied = true;
        try { Apply(); }
        catch (Exception e) { Log.Error("[Gameplay Niceties] Architect menu reorganization failed; leaving the menu as the mods defined it: " + e); }
    }

    private static void CachePostfix(MainTabWindow_Architect __instance)
    {
        if (Retired.Count == 0) return;
        var panels = __instance.desPanelsCached;
        bool removedSelected = false;
        for (int i = panels.Count - 1; i >= 0; i--)
        {
            if (!Retired.Contains(panels[i].def)) continue;
            if (__instance.selectedDesPanel == panels[i]) removedSelected = true;
            panels.RemoveAt(i);
        }
        if (removedSelected) __instance.selectedDesPanel = null;
    }

    private static void Apply()
    {
        nestedType = AccessTools.TypeByName("BetterArchitect.NestedCategoryExtension");
        parentField = nestedType == null ? null : AccessTools.Field(nestedType, "parentCategory");

        var other = DefDatabase<DesignationCategoryDef>.GetNamedSilentFail(OtherDef);
        if (other == null) { Log.Warning("[Gameplay Niceties] GN_Other category missing; leaving the architect menu alone."); return; }

        var buildables = DefDatabase<TerrainDef>.AllDefsListForReading.Cast<BuildableDef>()
            .Concat(DefDatabase<ThingDef>.AllDefsListForReading.Cast<BuildableDef>())
            .Where(b => b.designationCategory != null)
            .ToList();

        MergeStorageParents(buildables);
        ApplyOverrides(buildables);

        // 1. Which buildables sit in a mod-made, un-adopted category?
        var movers = buildables.Where(b => IsModMade(b.designationCategory)).ToList();

        // 2. One sub-tab per owning mod, created in a stable order.
        var tabByPack = new Dictionary<ModContentPack, DesignationCategoryDef>();
        var packs = movers.Select(b => OwnerOf(b)).Where(p => p != null).Distinct()
            .OrderBy(p => p.PackageIdPlayerFacing, StringComparer.OrdinalIgnoreCase).ToList();
        for (int i = 0; i < packs.Count; i++)
            tabByPack[packs[i]] = MakeModTab(packs[i], other, i, packs.Count);

        // 3. Destination per buildable; dropdown-group members move together.
        var target = new Dictionary<BuildableDef, DesignationCategoryDef>();
        foreach (var b in movers)
        {
            var owner = OwnerOf(b);
            target[b] = owner != null && tabByPack.TryGetValue(owner, out var tab) ? tab : other;
        }
        foreach (var group in movers.Where(b => b.designatorDropdown != null).GroupBy(b => b.designatorDropdown))
        {
            var dest = target[group.OrderBy(b => b.defName, StringComparer.Ordinal).First()];
            foreach (var member in group) target[member] = dest;
        }
        var emptied = new HashSet<DesignationCategoryDef>(movers.Select(b => b.designationCategory));
        foreach (var kv in target) kv.Key.designationCategory = kv.Value;

        // 4. Hide the mod categories we emptied, and "Other" itself if nothing ended up there.
        var counts = new Dictionary<DesignationCategoryDef, int>();
        foreach (var b in buildables) counts[b.designationCategory] = counts.TryGetValue(b.designationCategory, out var c) ? c + 1 : 1;
        var all = DefDatabase<DesignationCategoryDef>.AllDefsListForReading;
        var memo = new Dictionary<DesignationCategoryDef, bool>();
        foreach (var def in emptied.Concat(new[] { other }))
            if (!HasContent(def, all, counts, memo, new HashSet<DesignationCategoryDef>())) Retired.Add(def);

        var inOther = target.Where(kv => kv.Value == other).Select(kv => kv.Key.defName).ToList();
        Log.Message("[Gameplay Niceties] Architect menu: left vanilla/Better Architect placement alone; " + target.Count
            + " mod buildables from " + emptied.Count + " mod-made categories moved into " + packs.Count + " per-mod sub-tabs under Other ("
            + inOther.Count + " directly in Other" + (inOther.Count == 0 ? "" : ": " + string.Join(", ", inOther.Take(60)) + (inOther.Count > 60 ? ", ..." : ""))
            + "); " + Retired.Count + " empty categories hidden. Sub-tabs: "
            + string.Join(", ", packs.Select(p => p.Name + "=" + target.Count(kv => kv.Value == tabByPack[p]))));
        LogTabTree(all, buildables);
        if (DumpLayout) DumpLayoutFile(all, buildables);
    }

    // TEMPORARY diagnostic: write the whole final layout (tabs, owning mods, every buildable) to a text file
    // on each game load so placement problems can be traced to a defName and a mod. Set false to stop.
    private const bool DumpLayout = true;

    // One-by-one placements, applied before anything else: buildable defName -> category defName. Each entry
    // is a decision about where a single item belongs; the category must exist (it is skipped and logged if not).
    private static readonly Dictionary<string, string> Placements = new Dictionary<string, string>
    {
        ["RFF_ExcavationPit"] = "Ferny_ProcessingProduction",   // Fertile Fields: belongs under Refine
        ["DrugCabinet"] = "Ferny_Medical",
        ["DrugCabinet_Fridge"] = "Ferny_Medical",
        ["PFK_AdaptiveClothingRack"] = "Ferny_GearStorage",
        ["sbz_CorpseSpot"] = "Ferny_GeneralStorage",
        ["SUN_MedicalAnimalBed"] = "Ferny_AnimalBedding",
        ["sd_chickennest"] = "Ferny_Ranching",                  // Husbandry
        ["Owl_Fencepost_TorchLamp"] = "Ferny_Lighting",
        ["Owl_Fencepost_Lamp"] = "Ferny_Lighting",
        ["Owl_Fencepost_Chemlamp"] = "Ferny_Lighting",
        ["AirConOutdoorUnit"] = "Ferny_Cooling",                 // Dubs Bad Hygiene air-con and freezer parts
        ["AirconIndoorUnit"] = "Ferny_Cooling",
        ["FreezerUnit"] = "Ferny_Cooling",
        ["airPipe"] = "Ferny_Cooling",
        ["airPipeHidden"] = "Ferny_Cooling",
        ["AtmosphericHeater"] = "Ferny_Heating",
        ["StylingStation"] = "Ideology",                         // Culture
        ["RFF_PoweredExcavator"] = "Ferny_ProcessingProduction",  // Refine
        ["TableMending"] = "Ferny_Production",                    // Produce
        ["SeedPackingCraftingSpot"] = "Ferny_Production",         // Fertile Fields seed packing spot and bench
        ["SeedPackingBench"] = "Ferny_Production",
        ["CaravanPackingSpot"] = "Ferny_ColonyLocations",        // Manage > Locations (was Animals > Travel)

        // Furnish > Fixtures (nothing else in the mod list fills it)
        ["PFS_HoloGlassPanel"] = "Ferny_Fixtures",
        ["PFS_HoloGlassDesktop"] = "Ferny_Fixtures",
        ["PFS_MiniHoloGlass"] = "Ferny_Fixtures",
        ["ucp_register"] = "Ferny_Fixtures",
        ["ucp_remote"] = "Ferny_Fixtures",

        // Items that sat loose in the top-level Decorate tab, sorted into its existing sub-tabs
        ["LTS_ArchStone"] = "Ferny_Framing",                      // Frames
        ["LTS_ArchWood"] = "Ferny_Framing",
        ["LTS_LargeArchStone"] = "Ferny_Framing",
        ["LTS_LargestArchStone"] = "Ferny_Framing",
        ["LTS_FuturisticDoorFrame"] = "Ferny_Framing",
        ["LTS_FuturisticLargeDoorFrame"] = "Ferny_Framing",
        ["LTS_MetalFrameL"] = "Ferny_Framing",
        ["LTS_SimpleDoorFrame"] = "Ferny_Framing",
        ["LTS_SimpleDoorFrameL"] = "Ferny_Framing",
        ["LTS_SimpleLargeDoorFrame"] = "Ferny_Framing",
        ["LTS_PathA"] = "Ferny_DecoOutdoor",                      // Outdoor
        ["LTS_PathB"] = "Ferny_DecoOutdoor",
        ["LTS_PathC"] = "Ferny_DecoOutdoor",
        ["LTS_LumberBorderCorner"] = "Ferny_DecoOutdoor",
        ["LTS_LumberBorderEdge"] = "Ferny_DecoOutdoor",
        ["LTS_StoneBorderCorner"] = "Ferny_DecoOutdoor",
        ["LTS_StoneBorderEdge"] = "Ferny_DecoOutdoor",
        ["LTS_TilesBorderCorner"] = "Ferny_DecoOutdoor",
        ["LTS_TilesBorderEdge"] = "Ferny_DecoOutdoor",
        ["LTS_TilesBorderInvertedEdge"] = "Ferny_DecoOutdoor",
        ["LTS_WarningBorderCorner"] = "Ferny_DecoOutdoor",
        ["LTS_WarningBorderEdge"] = "Ferny_DecoOutdoor",
        ["ucp_picnic1x1c"] = "Ferny_DecoOutdoor",
        ["ucp_picnic1x2c"] = "Ferny_DecoOutdoor",
        ["ucp_picnic2x1c"] = "Ferny_DecoOutdoor",
        ["ucp_picnic2x2c"] = "Ferny_DecoOutdoor",
        ["ucp_picnic2x4c"] = "Ferny_DecoOutdoor",
        ["ucp_picnic4x2c"] = "Ferny_DecoOutdoor",
        ["RGK_window"] = "Ferny_Windows",                         // Gloomy's plain window was filed under Walls
        ["PFS_TabletopPlant"] = "Ferny_DecoPlants",               // Plants
        ["PFS_DecoTablewareE"] = "Ferny_DecoPlants",              // artificial rose
        ["PFS_ObsidianFigurine"] = "Ferny_DecoArt",               // Art
        ["PFS_DecoTablewareA"] = "Ferny_Tables",                  // tableware sits on Furnish > Tables
        ["PFS_DecoTablewareB"] = "Ferny_Tables",
        ["PFS_DecoTablewareC"] = "Ferny_Tables",
        ["PFS_DecoTablewareD"] = "Ferny_Tables",
        ["RGK_Teaset"] = "Ferny_Tables",
        ["PFK_Ball"] = "Ferny_Decorations",                       // loose in Decorate (not Art); toys, plushies and teddies below -> Decorate > Art
        ["PFK_GiantPlushie"] = "Ferny_DecoArt",
        ["PFK_GiantPlushieB"] = "Ferny_DecoArt",
        ["PFK_GiantPlushieM"] = "Ferny_DecoArt",
        ["PFK_PKCDog"] = "Ferny_DecoArt",
        ["PFK_PKCRobo"] = "Ferny_DecoArt",
        ["PKC_DecorPlushie"] = "Ferny_DecoArt",
        ["PKC_DecorPlushieL"] = "Ferny_DecoArt",
        ["GL_Teddy"] = "Ferny_DecoArt",
        ["PFS_MetalTeddyBear"] = "Ferny_DecoArt",
        ["PFK_WoodenToy"] = "Ferny_DecoArt",
        ["PFK_WoodenToyB"] = "Ferny_DecoArt",
        ["PFK_WoodenToyC"] = "Ferny_DecoArt",
        ["PFK_WoodenToyD"] = "Ferny_DecoArt",
        ["PFK_WoodenToyS"] = "Ferny_DecoArt",
        ["PFK_WoodenToySB"] = "Ferny_DecoArt",
        ["PFK_WoodenToySC"] = "Ferny_DecoArt",
        ["PFK_WoodenToySD"] = "Ferny_DecoArt",
    };

    private static void ApplyOverrides(List<BuildableDef> buildables)
    {
        int moved = 0;
        var missing = new List<string>();
        var bedFacilities = BedFacilities();
        foreach (var b in buildables)
        {
            string wanted = Placements.TryGetValue(b.defName, out var explicitCat) ? explicitCat
                : NotAFloor(b) ?? FurniturePlacement(b, bedFacilities) ?? MaterialFloor(b) ?? NoCatchAllTab(b);
            if (wanted == null) continue;
            var dest = DefDatabase<DesignationCategoryDef>.GetNamedSilentFail(wanted);
            if (dest == null) { missing.Add(b.defName + "->" + wanted); continue; }
            if (b.designationCategory == dest) continue;
            b.designationCategory = dest;
            moved++;
        }
        if (notFloors.Count > 0)
            Log.Message("[Gameplay Niceties] Architect menu: " + notFloors.Count + " non-terrain items taken out of Floors: " + string.Join(", ", notFloors.Take(40)));
        Log.Message("[Gameplay Niceties] Architect menu: " + moved + " buildables placed by override"
            + (missing.Count == 0 ? "" : "; categories missing for " + string.Join(", ", missing.Take(20))));
    }

    // Only terrain is a floor. A rug or carpet that is a *building* (it has a thing def, not a terrain def) that a mod
    // filed under Floors, or under any tab nested in Floors, goes to Rugs (Decorate otherwise). Applies to every mod.
    private static string NotAFloor(BuildableDef b)
    {
        if (b is not ThingDef t || IsDefaultPack(b.modContentPack) || !InFloorsTree(b.designationCategory)) return null;   // the game's and DLCs' own floor-area items (Ideology slabs) are Better Architect defaults
        string name = t.defName + " " + t.label;
        bool rugLike = name.IndexOf("rug", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("carpet", StringComparison.OrdinalIgnoreCase) >= 0
            || name.IndexOf("runner", StringComparison.OrdinalIgnoreCase) >= 0;
        notFloors.Add(t.defName);
        return rugLike ? "Ferny_DecoRugs" : "Ferny_Decorations";
    }

    private static readonly List<string> notFloors = new List<string>();

    private static bool InFloorsTree(DesignationCategoryDef category)
    {
        for (int i = 0; i < 8 && category != null; i++)
        {
            if (category.defName == "Floors") return true;
            category = ParentOf(category);
        }
        return false;
    }

    // Material floors: terrain filed directly under Floors (not in one of its material sub-tabs) goes to the sub-tab of
    // the material it is built from, whichever mod made it: stone blocks -> Stone, wood -> Wood, cloth or other fabric
    // -> Carpet, a metal (steel...) -> Metal unless it is labelled as a tile (tile floors stay put, to be sorted by
    // hand). Vinyl costs chemfuel, so it is recognised by its label and goes to Clean.
    private static string MaterialFloor(BuildableDef b)
    {
        if (b is not TerrainDef terrain || b.designationCategory?.defName != "Floors" || terrain.costList == null) return null;
        string label = terrain.label ?? "";
        if (label.IndexOf("vinyl", StringComparison.OrdinalIgnoreCase) >= 0) return "Ferny_FloorsClean";
        bool isTile = label.IndexOf("tile", StringComparison.OrdinalIgnoreCase) >= 0;
        string metal = null;
        foreach (var cost in terrain.costList)
        {
            var thing = cost.thingDef;
            if (thing == null) continue;
            var stuff = thing.stuffProps?.categories;
            if (thing.thingCategories != null && thing.thingCategories.Contains(ThingCategoryDefOf.StoneBlocks)) return "Ferny_FloorsStone";
            if (stuff != null && stuff.Contains(StuffCategoryDefOf.Woody)) return "Ferny_FloorsWood";
            if (stuff != null && stuff.Contains(StuffCategoryDefOf.Fabric)) return "Ferny_FloorsCarpet";
            if (stuff != null && stuff.Contains(StuffCategoryDefOf.Metallic) && !isTile) metal = "Ferny_FloorsMetal";
        }
        return metal;
    }

    // Storage gets no "other" bucket: what is filed directly in the Storage tab goes to General (explicit placements
    // above take precedence). Environment keeps its own "other" for genuinely unknown items.
    private static string NoCatchAllTab(BuildableDef b)
    {
        switch (b.designationCategory?.defName)
        {
            case "Ferny_Storage": return "Ferny_GeneralStorage";
            default: return null;
        }
    }

    // Everything any bed lists as a facility it can link to (bedside tables, dressers, end tables...). Read from the
    // beds' own definitions, so it covers every mod without naming any.
    private static HashSet<ThingDef> BedFacilities()
    {
        var set = new HashSet<ThingDef>();
        foreach (var bed in DefDatabase<ThingDef>.AllDefsListForReading)
        {
            if (!bed.IsBed || bed.comps == null) continue;
            foreach (var comp in bed.comps)
                if (comp is CompProperties_AffectedByFacilities fac && fac.linkableFacilities != null)
                    foreach (var f in fac.linkableFacilities) set.Add(f);
        }
        return set;
    }

    // Self-sorting furniture rules, in order, for things Better Architect filed under Seating or Tables (so its own
    // careful placements elsewhere are untouched), plus all of [LTS] Furnishing, which it files by a whole-base rule:
    //  - a bed -> Bedroom (animal bed -> Animal bedding)
    //  - a facility that beds link to (bedside table, dresser) -> Bedroom, even though it has an eating surface
    //  - something pawns sit on -> Seating
    //  - an eating surface that is not a bed facility -> Tables (pawns can sit at it and eat)
    // Anything else stays where Better Architect put it.
    private static string FurniturePlacement(BuildableDef b, HashSet<ThingDef> bedFacilities)
    {
        if (b is not ThingDef t || t.building == null) return null;
        string current = b.designationCategory?.defName;
        bool lts = string.Equals(b.modContentPack?.PackageIdPlayerFacing, "LimeTreeSnake.Furnishing", StringComparison.OrdinalIgnoreCase);
        if (!lts && current != "Ferny_Tables" && current != "Ferny_Seating") return null;
        if (t.IsBed) return lts ? (t.building.bed_humanlike ? "Ferny_Bedroom" : "Ferny_AnimalBedding") : null;
        if (bedFacilities.Contains(t) && !t.building.isSittable) return "Ferny_Bedroom";
        if (!lts) return null;
        if (t.building.isSittable) return "Ferny_Seating";
        if (t.surfaceType == SurfaceType.Eat) return "Ferny_Tables";
        return null;
    }

    private static void DumpLayoutFile(List<DesignationCategoryDef> all, List<BuildableDef> buildables)
    {
        try
        {
            string Pack(Def d) => d.modContentPack == null ? "(no mod)" : d.modContentPack.Name + " <" + d.modContentPack.PackageIdPlayerFacing + ">";
            var byCat = buildables.GroupBy(b => b.designationCategory).ToDictionary(g => g.Key, g => g.OrderBy(b => b.defName, StringComparer.Ordinal).ToList());
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("Architect menu layout (written by Gameplay Niceties; delete DumpLayout to stop). Format:");
            sb.AppendLine("TAB label [defName] order N | defined by mod | hidden?   then each buildable: defName \"label\" | kind | defined by mod");
            var printed = new HashSet<DesignationCategoryDef>();
            void Tab(DesignationCategoryDef d, string indent)
            {
                printed.Add(d);
                sb.AppendLine(indent + "TAB " + d.label + " [" + d.defName + "] order " + d.order + " | " + Pack(d) + (Retired.Contains(d) ? " | HIDDEN" : "")
                    + (IsGated(d) ? " | gated" : ""));
                if (byCat.TryGetValue(d, out var items))
                    foreach (var b in items)
                        sb.AppendLine(indent + "  - " + b.defName + " \"" + b.label + "\" | " + (b is TerrainDef ? "terrain" : "thing") + " | " + Pack(b));
                foreach (var child in all.Where(c => ParentOf(c) == d).OrderByDescending(c => c.order))
                    if (!printed.Contains(child)) Tab(child, indent + "    ");
            }
            foreach (var top in all.Where(d => ParentOf(d) == null).OrderByDescending(d => d.order)) Tab(top, "");
            var rest = all.Where(d => !printed.Contains(d)).ToList();
            if (rest.Count > 0)
            {
                sb.AppendLine("UNREACHED (nested under something that is not top-level):");
                foreach (var d in rest) Tab(d, "  ");
            }
            string path = System.IO.Path.Combine(GenFilePaths.SaveDataFolderPath, "architect-menu-layout.txt");
            System.IO.File.WriteAllText(path, sb.ToString());
            Log.Message("[Gameplay Niceties] Architect menu layout written to " + path + " (" + buildables.Count + " buildables, " + all.Count + " categories).");
        }
        catch (Exception e) { Log.Warning("[Gameplay Niceties] Could not write the architect menu layout: " + e.Message); }
    }

    // Two top-level tabs both called "Store"/"Storage" (Better Architect's own plus another mod's) are one
    // tab to a player: fold the extras into Better Architect's (or, without it, the first by defName), moving
    // their sub-tabs and buildables across and hiding the husk.
    private static void MergeStorageParents(List<BuildableDef> buildables)
    {
        var all = DefDatabase<DesignationCategoryDef>.AllDefsListForReading;
        var tops = all.Where(d => d.defName != OtherDef && !d.defName.StartsWith(ModTabPrefix, StringComparison.Ordinal)
                && ParentOf(d) == null && !IsGated(d) && IsStorageLabel(d.label))
            .OrderBy(d => d.defName, StringComparer.Ordinal).ToList();
        if (tops.Count < 2) return;
        var primary = tops.FirstOrDefault(d => d.defName == "Ferny_Storage") ?? tops[0];
        foreach (var dup in tops.Where(d => d != primary))
        {
            int kids = 0, items = 0;
            foreach (var child in all)
                if (ParentOf(child) == dup) { SetParent(child, primary); kids++; }
            foreach (var b in buildables)
                if (b.designationCategory == dup) { b.designationCategory = primary; items++; }
            Retired.Add(dup);
            Log.Message("[Gameplay Niceties] Architect menu: merged storage tab " + dup.defName + " ('" + dup.label + "') into "
                + primary.defName + " ('" + primary.label + "'): " + kids + " sub-tabs and " + items + " buildables moved.");
        }
    }

    private static bool IsStorageLabel(string label)
    {
        label = label?.Trim();
        return string.Equals(label, "store", StringComparison.OrdinalIgnoreCase) || string.Equals(label, "storage", StringComparison.OrdinalIgnoreCase);
    }

    // The final tab tree (top-level tabs, their sub-tabs, buildable counts) so a layout surprise can be traced
    // to a defName without guessing.
    private static void LogTabTree(List<DesignationCategoryDef> all, List<BuildableDef> buildables)
    {
        var counts = new Dictionary<DesignationCategoryDef, int>();
        foreach (var b in buildables) counts[b.designationCategory] = counts.TryGetValue(b.designationCategory, out var c) ? c + 1 : 1;
        string Desc(DesignationCategoryDef d) => (d.label ?? "?") + " [" + d.defName + "] " + (counts.TryGetValue(d, out var n) ? n : 0);
        var lines = new List<string>();
        foreach (var top in all.Where(d => ParentOf(d) == null && !Retired.Contains(d)).OrderByDescending(d => d.order))
        {
            var kids = all.Where(d => ParentOf(d) == top && !Retired.Contains(d)).OrderByDescending(d => d.order).Select(Desc).ToList();
            lines.Add("  " + Desc(top) + (kids.Count == 0 ? "" : " > " + string.Join("; ", kids)));
        }
        Log.Message("[Gameplay Niceties] Architect menu tree (top-level tabs, > sub-tabs; label [defName] buildables):\n" + string.Join("\n", lines));
    }

    // Defined by a mod other than the game, its DLCs and Better Architect, and not nested by anything
    // (a nested mod category was placed by Better Architect's own patches, which are the defaults).
    private static bool IsModMade(DesignationCategoryDef category)
    {
        if (category.defName == OtherDef || category.defName.StartsWith(ModTabPrefix, StringComparison.Ordinal)) return false;
        if (IsDefaultPack(category.modContentPack)) return false;
        if (IsGated(category)) return false;
        return ParentOf(category) == null;
    }

    private static bool IsDefaultPack(ModContentPack pack) =>
        pack == null || pack.IsOfficialMod || pack == ourPack
        || string.Equals(pack.PackageIdPlayerFacing, "ferny.betterarchitect", StringComparison.OrdinalIgnoreCase);

    // The mod that defined the buildable itself; null when that is the game, a DLC, Better Architect or unknown.
    private static ModContentPack OwnerOf(BuildableDef b) => IsDefaultPack(b.modContentPack) ? null : b.modContentPack;

    private static DesignationCategoryDef MakeModTab(ModContentPack pack, DesignationCategoryDef parent, int rank, int total)
    {
        string name = ModTabPrefix + new string(pack.PackageIdPlayerFacing.Where(char.IsLetterOrDigit).ToArray());
        var def = DefDatabase<DesignationCategoryDef>.GetNamedSilentFail(name);
        if (def == null)
        {
            def = new DesignationCategoryDef
            {
                defName = name,
                label = pack.Name,
                description = "Buildings added by " + pack.Name + ".",
                order = total - rank,   // tabs sort by descending order, so this reads alphabetically
                specialDesignatorClasses = new List<Type> { typeof(Designator_Cancel), typeof(Designator_Deconstruct) },
                modContentPack = ourPack,
            };
            def.ResolveDefNameHash();
            DefDatabase<DesignationCategoryDef>.Add(def);
        }
        SetParent(def, parent);
        return def;
    }

    private static bool IsGated(DesignationCategoryDef def) =>
        def.minMonolithLevel > 0 || (def.researchPrerequisites != null && def.researchPrerequisites.Count > 0);

    private static bool HasContent(DesignationCategoryDef def, List<DesignationCategoryDef> all,
        Dictionary<DesignationCategoryDef, int> counts, Dictionary<DesignationCategoryDef, bool> memo, HashSet<DesignationCategoryDef> visiting)
    {
        if (memo.TryGetValue(def, out var known)) return known;
        if (!visiting.Add(def)) return false;   // a parent cycle in someone's data must not hang the load
        bool has = IsGated(def) || counts.ContainsKey(def)
            || def.specialDesignatorClasses.Any(t => !TrivialSpecials.Contains(t.Name));
        if (!has)
            foreach (var child in all)
                if (ParentOf(child) == def && HasContent(child, all, counts, memo, visiting)) { has = true; break; }
        visiting.Remove(def);
        memo[def] = has;
        return has;
    }

    private static DesignationCategoryDef ParentOf(DesignationCategoryDef def)
    {
        if (parentField == null || def.modExtensions == null) return null;
        foreach (var ext in def.modExtensions)
            if (ext != null && nestedType.IsInstanceOfType(ext)) return parentField.GetValue(ext) as DesignationCategoryDef;
        return null;
    }

    private static void SetParent(DesignationCategoryDef def, DesignationCategoryDef parent)
    {
        if (parentField == null) return;
        DefModExtension ext = def.modExtensions?.FirstOrDefault(e => e != null && nestedType.IsInstanceOfType(e));
        if (ext == null)
        {
            ext = (DefModExtension)Activator.CreateInstance(nestedType);
            (def.modExtensions ??= new List<DefModExtension>()).Add(ext);
        }
        parentField.SetValue(ext, parent);
    }
}
