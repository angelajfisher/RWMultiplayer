using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MultifactionCompat.UIRethemed;

/// <summary>
/// Safety net for future UI Rethemed updates. Any saved game/world/map component an UI Rethemed
/// assembly adds is state the simulation could read, so it is listed here as either synced by a
/// channel, or reviewed and found to be observation-only. A component that is neither is reported
/// at startup, so a new feature cannot silently become an unsynced desync source.
/// </summary>
internal static class ComponentAudit
{
    private const string PackagePrefix = "LazyFridayStudio.UIRethemed";

    // Reviewed 2026-12-12 against Core 1.40.1, History 1.3.0, Work 1.10.0: these only record or
    // sample game state for the mod's own graphs and history pages and never write simulation state.
    private static readonly string[] ObservationOnly =
    {
        "UIRethemed.Core.TrendBook",
        "UIRethemed.History.WorkRecord",
        "UIRethemed.History.OwnGraph",
        "UIRethemed.History.CombatRecord",
    };

    private static readonly string[] Synced =
    {
        "UIRethemed.Work.TaskPriorities",
        "UIRethemed.Work.WorkSchedules",
        "UIRethemed.Work.WorkRoles",
    };

    public static void Run()
    {
        var mods = LoadedModManager.RunningModsListForReading
            .Where(m => m.PackageId.StartsWith(PackagePrefix.ToLowerInvariant(), StringComparison.Ordinal))
            .ToList();
        if (mods.Count == 0) return;

        Log.Message($"{StateSync.Tag} found {mods.Count} UI Rethemed mod(s): " +
                    string.Join(", ", mods.Select(m => m.Name + " " + (m.ModMetaData?.ModVersion ?? "?"))));

        var unknown = new List<string>();
        foreach (var mod in mods)
        foreach (var assembly in mod.assemblies.loadedAssemblies)
        {
            Type[] types;
            try { types = assembly.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }

            foreach (var type in types)
            {
                if (type.IsAbstract) continue;
                if (!typeof(GameComponent).IsAssignableFrom(type) && !typeof(WorldComponent).IsAssignableFrom(type)
                    && !typeof(MapComponent).IsAssignableFrom(type)) continue;
                if (IsListed(type, Synced) || IsListed(type, ObservationOnly)) continue;
                unknown.Add(type.FullName);
            }
        }

        if (unknown.Count > 0)
            Log.Warning($"{StateSync.Tag} saved state this addon has not reviewed: {string.Join(", ", unknown)}. " +
                        "If the simulation reads it and the UI edits it directly, it will desync; report it so a channel can be added.");
    }

    private static bool IsListed(Type type, string[] names)
    {
        for (var t = type; t != null; t = t.BaseType)
            if (names.Contains(t.FullName)) return true;
        return false;
    }
}
