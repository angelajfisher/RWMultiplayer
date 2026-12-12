using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace UpstreamCompatBridge.RotR
{
    internal static class WeddingSyncPatch
    {
        internal static FieldInfo AssignedCouple;
        static Type starterType;

        internal static void Install(Harmony harmony)
        {
            starterType = AccessTools.TypeByName("RomanceOnTheRim.Comp_MarriageStarter");
            if (starterType == null)
            {
                Log.Message("[Upstream Compat Bridge] Romance on the Rim absent; manual wedding patch inactive.");
                return;
            }
            AssignedCouple = AccessTools.Field(starterType, "AssignedMarryingCouple");
            var original = AccessTools.DeclaredMethod(starterType, "TryStartMarriageCeremonyManually", Type.EmptyTypes);
            if (AssignedCouple?.FieldType != typeof(Pair<Pawn, Pawn>?) || original == null || original.ReturnType != typeof(void))
                throw new InvalidOperationException("Unsupported Romance on the Rim marriage starter signature.");
            // CurrentMap supplies the map simulation/RNG context. These built-in
            // Thing/Pawn references carry the explicit selection, not UI component state.
            MP.RegisterSyncMethod(typeof(WeddingSyncPatch), nameof(StartWedding))
                .SetContext(SyncContext.CurrentMap).CancelIfAnyArgNull();
            harmony.Patch(original, prefix: new HarmonyMethod(typeof(WeddingSyncPatch), nameof(Prefix)) { priority = Priority.First });
            Log.Message("[Upstream Compat Bridge] Manual wedding command synchronized with explicit spot and couple.");
        }

        internal static bool TryGetRequest(ThingComp starter, out Thing spot, out Pawn first, out Pawn second)
        {
            spot = starter?.parent; first = null; second = null;
            if (starter == null || AssignedCouple == null || !AssignedCouple.DeclaringType.IsInstanceOfType(starter)) return false;
            // A non-null Nullable<Pair<...>> boxes as Pair<...>.
            if (!(AssignedCouple.GetValue(starter) is Pair<Pawn, Pawn> couple)) return false;
            first = couple.First; second = couple.Second;
            return spot != null && first != null && second != null;
        }

        internal static bool Prefix(ThingComp __instance)
        {
            if (!MP.IsInMultiplayer) return true;
            if (TryGetRequest(__instance, out var spot, out var first, out var second))
                StartWedding(spot, first, second);
            // Never create a lord directly from the local UI. Dialog cleanup can
            // clear its selection immediately; the command has captured the references.
            return false;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void StartWedding(Thing spot, Pawn first, Pawn second)
        {
            // The registered method's MP wrapper queues calls made in the interface.
            // Fail closed if invoked directly without that wrapper in multiplayer.
            if (MP.IsInMultiplayer && !MP.IsExecutingSyncCommand) return;
            if (spot == null || first == null || second == null || first == second
                || !spot.Spawned || !first.Spawned || !second.Spawned
                || spot.Destroyed || first.Dead || second.Dead
                || spot.def != ThingDefOf.MarriageSpot || spot.Map != first.Map || spot.Map != second.Map
                || (MP.IsInMultiplayer && Find.CurrentMap != spot.Map)
                || first.Faction == null || spot.Faction != first.Faction
                || !first.relations.DirectRelationExists(PawnRelationDefOf.Fiance, second)
                || !second.relations.DirectRelationExists(PawnRelationDefOf.Fiance, first))
            {
                Reject("The selected wedding spot or engaged couple is no longer available.");
                return;
            }
            foreach (Lord lord in spot.Map.lordManager.lords)
            {
                // Covers duplicate clicks and an automatic ceremony starting while
                // the queued manual request was in flight. Leave existing ceremonies alone.
                if (lord.LordJob is LordJob_Joinable_MarriageCeremony)
                {
                    Reject("A marriage ceremony is already in progress on this map.");
                    return;
                }
            }
            var reason = new StringBuilder();
            if (!MarriageSpotUtility.IsValidMarriageSpotFor(spot.Position, first, second, reason))
            {
                Reject(reason.Length == 0 ? "The selected wedding spot is no longer usable." : reason.ToString());
                return;
            }
            var job = new LordJob_Joinable_MarriageCeremony(first, second, spot.Position);
            LordMaker.MakeNewLord(first.Faction, job, spot.Map, job.OrganizerIsStartingPawn ? new[] { first } : null);
            Messages.Message("MessageNewMarriageCeremony".Translate(first.LabelShort, second.LabelShort,
                first.Named("PAWN1"), second.Named("PAWN2")), new TargetInfo(spot.Position, spot.Map), MessageTypeDefOf.PositiveEvent);
        }
        static void Reject(string message) { Messages.Message(message, MessageTypeDefOf.RejectInput, false); }
    }
}
