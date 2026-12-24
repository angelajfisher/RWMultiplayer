using System;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace GameplayNiceties;

// Assign Animal Food reuses vanilla's "feed patient" work giver for every patient and always words the
// failure as "no food matches the animal's "<policy>" food policy", so a child or adult colonist that
// can't be fed under their food policy is called an animal in the right-click menu. Only the wording is
// changed (display text on the job-fail reason); whether the pawn can be fed is untouched.
internal static class FeedPatientMessagePatch
{
    private const string ModAnimalKey = "AssignAnimalFoodSickNoFoodMatchingPolicy";
    private const string OurKey = "GameplayNicetiesFeedPatientNoFoodMatchingPolicy";

    internal static void Install()
    {
        if (!ModsConfig.IsActive("nercury.AssignAnimalFood")) return;

        var harmony = new Harmony("angelajfisher.gameplayniceties.feedpatientmessage");
        try
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(WorkGiver_FeedPatient), nameof(WorkGiver_FeedPatient.HasJobOnThing)),
                postfix: new HarmonyMethod(typeof(FeedPatientMessagePatch), nameof(FixWording))
                {
                    priority = Priority.Last,
                    after = new[] { "Everyone.AssignAnimalFood" }
                });
        }
        catch (Exception e)
        {
            harmony.UnpatchAll(harmony.Id);
            Log.Error("[Gameplay Niceties] Feed-patient message patch failed and was rolled back: " + e);
        }
    }

    private static void FixWording(Thing t, bool __result)
    {
        if (__result || !(t is Pawn patient) || !patient.RaceProps.Humanlike || !JobFailReason.HaveReason) return;
        string label = patient.foodRestriction?.CurrentFoodPolicy?.label;
        if (label == null || !ModAnimalKey.CanTranslate()) return;
        if (JobFailReason.Reason != ModAnimalKey.Translate(label).ToString()) return;
        JobFailReason.Is(OurKey.Translate(label), null);
    }
}
