using System;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace UpstreamCompatBridge;

// RealDining's food-variety bonus dereferences pawn.needs.mood unchecked, so a
// humanlike without a mood (a ghoul) throws while finishing a meal. A plain bug
// in that mod, so bridge-category.
internal static class RealDiningMoodlessPatch
{
    internal static bool RequiresUpstreamFix { get; private set; }

    internal static void InstallIfNeeded()
    {
        var type = AccessTools.TypeByName("YC.RealDining.Patch.FoodAbout.Toils_Ingest_FinalizeIngest");
        var method = type == null ? null : AccessTools.DeclaredMethod(type, "moodAdd", new[] { typeof(Pawn), typeof(Thing) });
        if (method == null) return;

        var harmony = new Harmony("angelajfisher.upstreamcompatbridge.realdiningmood");
        try
        {
            // Skipping a mood bonus for a moodless pawn is right even if RealDining
            // adds its own check, so always patch. The IL test below is only a
            // guess that drives the removal notice.
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(RealDiningMoodlessPatch), nameof(HasMood)));
            Log.Message("[Upstream Compat Bridge] RealDining food-variety mood bonus skips pawns without a mood.");
            // A fixed build would branch on needs.mood right after loading it.
            var codes = PatchProcessor.GetOriginalInstructions(method);
            var mood = AccessTools.Field(typeof(Pawn_NeedsTracker), nameof(Pawn_NeedsTracker.mood));
            bool guarded = codes.Select((code, i) => code.LoadsField(mood) && i + 1 < codes.Count &&
                (codes[i + 1].opcode == OpCodes.Dup || codes[i + 1].opcode.FlowControl == FlowControl.Cond_Branch)).Any(x => x);
            RequiresUpstreamFix = !guarded;
        }
        catch (Exception e)
        {
            harmony.UnpatchAll(harmony.Id);
            Log.Error("[Upstream Compat Bridge] RealDining moodless-pawn patch failed and was rolled back: " + e);
        }
    }

    internal static bool HasMood(Pawn pawn) => pawn?.needs?.mood != null;
}
