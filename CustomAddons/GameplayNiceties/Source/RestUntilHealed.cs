using System;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace GameplayNiceties;

// "Rest until healed" lives on the LayDown job. Vanilla replaces that job when the patient starts
// watching something from bed and never copies the flag, so the order is silently lost and the
// patient may get up once the show ends. Both hooks run in the simulation, identically on all peers.
internal static class RestUntilHealedPatch
{
    internal static void Install()
    {
        var harmony = new Harmony("angelajfisher.gameplayniceties.restuntilhealed");
        try
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.StartJob)),
                prefix: new HarmonyMethod(typeof(RestUntilHealedPatch), nameof(CarryOrder)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.EndCurrentJob)),
                prefix: new HarmonyMethod(typeof(RestUntilHealedPatch), nameof(ResumeOrder)));
            Log.Message("[Gameplay Niceties] Rest-until-healed fix installed: watching from bed keeps the order.");
        }
        catch (Exception e)
        {
            harmony.UnpatchAll(harmony.Id);
            Log.Error("[Gameplay Niceties] Rest-until-healed patch failed and was rolled back: " + e);
        }
    }

    private static bool IsWatchJob(Job job) => typeof(JobDriver_WatchBuilding).IsAssignableFrom(job?.def?.driverClass);

    // Rest order -> watching from the same bed.
    private static void CarryOrder(Pawn_JobTracker __instance, Job newJob)
    {
        Job old = __instance.curJob;
        if (old == null || !old.restUntilHealed || old == newJob || !IsWatchJob(newJob)) return;
        Thing oldBed = (old.def == JobDefOf.LayDown ? old.targetA : old.targetC).Thing;
        if (oldBed is Building_Bed && newJob.targetC.Thing == oldBed) newJob.restUntilHealed = true;
    }

    // Watching ends on its own -> back to the rest order. Interruptions (new orders, drafting,
    // emergencies) end with other conditions and are left alone, as are queued player orders.
    private static void ResumeOrder(Pawn_JobTracker __instance, Pawn ___pawn, JobCondition condition, bool startNewJob)
    {
        Job job = __instance.curJob;
        if (!startNewJob || (condition != JobCondition.Succeeded && condition != JobCondition.Incompletable)) return;
        if (job == null || !job.restUntilHealed || !IsWatchJob(job) || __instance.jobQueue.Count > 0) return;
        if (!(job.targetC.Thing is Building_Bed bed) || !bed.Spawned) return;
        if (___pawn.Downed || !HealthAIUtility.ShouldSeekMedicalRest(___pawn)) return;
        Job rest = JobMaker.MakeJob(JobDefOf.LayDown, bed);
        rest.restUntilHealed = true;
        rest.playerForced = true;
        __instance.jobQueue.EnqueueFirst(rest, JobTag.Misc);
    }
}
