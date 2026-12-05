using HarmonyLib;
using RimWorld;
using Verse;

namespace UpstreamCompatBridge;

// Duplicate exact biocoding components write the same XML keys twice and
// register the same pawn reference twice. Keep the first component, matching
// the first saved codedPawn field; never merge different component settings.
internal static class BiocodeCompatibility
{
    internal static void Install()
    {
        new Harmony("angelajfisher.temporary-biocodable-compat").Patch(
            AccessTools.Method(typeof(Game), nameof(Game.LoadGame)),
            prefix: new HarmonyMethod(typeof(BiocodeCompatibility), nameof(BeforeLoadGame)));
    }

    internal static bool HasDuplicateWeaponComponents()
    {
        foreach (var def in DefDatabase<ThingDef>.AllDefsListForReading)
            if (def.IsWeapon && FindDuplicate(def) >= 0) return true;
        return false;
    }

    private static int FindDuplicate(ThingDef def)
    {
        if (def.comps == null) return -1;
        for (int i = 0; i < def.comps.Count; i++)
        {
            if (def.comps[i]?.GetType() != typeof(CompProperties_Biocodable)) continue;
            var first = (CompProperties_Biocodable)def.comps[i];
            if (first.compClass != typeof(CompBiocodable)) continue;
            for (int j = i + 1; j < def.comps.Count; j++)
            {
                if (def.comps[j]?.GetType() != typeof(CompProperties_Biocodable)) continue;
                var second = (CompProperties_Biocodable)def.comps[j];
                if (second.compClass == typeof(CompBiocodable) && second.biocodeOnEquip == first.biocodeOnEquip)
                    return j;
            }
        }
        return -1;
    }

    private static void BeforeLoadGame()
    {
        int removed = 0;
        foreach (var def in DefDatabase<ThingDef>.AllDefsListForReading)
        {
            if (!def.IsWeapon) continue;
            int duplicate;
            while ((duplicate = FindDuplicate(def)) >= 0)
            {
                def.comps.RemoveAt(duplicate);
                removed++;
            }
        }
        if (removed > 0) Log.Message($"[Compatibility Bridge] Removed {removed} identical duplicate weapon biocoding components before loading.");
    }
}
