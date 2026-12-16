using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace UpstreamCompatBridge;

// Doormats (Alias.Doormats, 1.3.2) ships textures named DoorMat*.png/.dds (capital M) but its defs ask for
// Things/Building/Doormat*, Doormat Medium/Big, Linked/DoormatLinked and DoormatLinkedIcon (lowercase m).
// Windows resolves file names case-insensitively so the author never saw it; the game's content lookup
// (ModContentHolder<T>.contentList, keyed by exact-case path) does not, so on macOS every doormat logged
// "Could not load Texture2D" plus "MatFrom with null sourceTex" and had no graphic (2026-12-16).
//
// The fix adds an alias key in the mod's own texture dictionary: for each texture path the mod's defs ask
// for that has no exact-case match, a file whose name differs only by case is registered under the
// requested name. Nothing is renamed or edited on disk. This must run before the defs' PostLoad
// callbacks load their graphics; callbacks queued with LongEventHandler.ExecuteWhenFinished run in queue
// order and the bridge's is queued from its constructor, before any def has loaded. If the author fixes
// the names, no alias is needed and RequiresUpstreamFix clears (bridge-category).
internal static class DoormatsTextureCaseFix
{
    const string PackageId = "alias.doormats";

    internal static bool RequiresUpstreamFix { get; private set; }

    internal static void InstallIfNeeded()
    {
        var pack = LoadedModManager.RunningModsListForReading.FirstOrDefault(
            m => string.Equals(m.PackageId, PackageId, StringComparison.OrdinalIgnoreCase));
        if (pack == null) return;

        try
        {
            var textures = pack.GetContentHolder<Texture2D>().contentList;
            var requested = new HashSet<string>();
            foreach (var def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (def.modContentPack != pack) continue;
                if (!string.IsNullOrEmpty(def.graphicData?.texPath)) requested.Add(def.graphicData.texPath);
                if (!string.IsNullOrEmpty(def.uiIconPath)) requested.Add(def.uiIconPath);
            }

            // Only built when something is missing, so a fixed upstream costs nothing here.
            Dictionary<string, string> byLower = null;
            int aliased = 0;
            foreach (var path in requested)
            {
                if (textures.ContainsKey(path)) continue;
                byLower ??= BuildCaseMap(textures);
                if (byLower.TryGetValue(path, out var actual) && actual != path)
                {
                    textures[path] = textures[actual];
                    aliased++;
                }
            }

            if (aliased == 0) return;
            RequiresUpstreamFix = true;
            Log.Message($"[Upstream Compat Bridge] Doormats: aliased {aliased} texture path(s) whose file-name case differs from the defs.");
        }
        catch (Exception e)
        {
            Log.Error("[Upstream Compat Bridge] Doormats texture-case fix failed: " + e);
        }
    }

    // Case-insensitive lookup of the mod's loaded texture keys; the first spelling wins if two differ only by case.
    static Dictionary<string, string> BuildCaseMap(Dictionary<string, Texture2D> textures)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in textures.Keys)
            if (!map.ContainsKey(key)) map[key] = key;
        return map;
    }
}
