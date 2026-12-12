using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace UpstreamCompatBridge.RotR
{
    // "Send away the betrothed" (outbound diplomatic marriage, caravan at the settlement) removed
    // the pawn from the caravan, changed their faction and sent the quest signal from a dialog
    // callback on the clicking client only. The confirmation now sends the caravan through a
    // synchronized command and the same steps run on every peer.
    internal static class MarriageSendAwayPatch
    {
        static Type compType;
        static FieldInfo betrothedField, signalField;
        static PropertyInfo activeRequest;

        internal static void Install(Harmony harmony)
        {
            compType = AccessTools.TypeByName("RomanceOnTheRim.DiplomaticMarriageComp");
            if (compType == null) return;
            var command = AccessTools.DeclaredMethod(compType, "FulfillRequestCommand", new[] { typeof(Caravan) });
            betrothedField = AccessTools.Field(compType, "betrothed");
            signalField = AccessTools.Field(compType, "finishedSignal");
            activeRequest = AccessTools.Property(compType, "ActiveRequest");
            if (command?.ReturnType != typeof(Command_Action) || betrothedField?.FieldType != typeof(Pawn)
                || signalField?.FieldType != typeof(string) || activeRequest?.PropertyType != typeof(bool))
                throw new InvalidOperationException("Unsupported Romance on the Rim marriage caravan comp.");
            MP.RegisterSyncMethod(typeof(MarriageSendAwayPatch), nameof(SendAway)).CancelIfAnyArgNull();
            harmony.Patch(command, postfix: new HarmonyMethod(typeof(MarriageSendAwayPatch), nameof(CommandPostfix)));
            Log.Message("[Upstream Compat Bridge] Outbound diplomatic marriage send-away synchronized.");
        }

        internal static void CommandPostfix(WorldObjectComp __instance, Caravan caravan, Command_Action __result)
        {
            if (!MP.IsInMultiplayer || __result == null) return;
            var betrothed = (Pawn)betrothedField.GetValue(__instance);
            __result.action = () => Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                "RotR_DiplomaticMarriageCaravan_Confirm".Translate(betrothed.Named("betrothed")),
                () => SendAway(caravan)));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void SendAway(Caravan caravan)
        {
            if (!MP.IsInMultiplayer || !MP.IsExecutingSyncCommand) return;
            var settlement = CaravanVisitUtility.SettlementVisitedNow(caravan);
            var comp = settlement?.AllComps.FirstOrDefault(c => compType.IsInstanceOfType(c));
            if (comp == null || !(bool)activeRequest.GetValue(comp)) return;
            var betrothed = (Pawn)betrothedField.GetValue(comp);
            if (betrothed == null || !caravan.PawnsListForReading.Contains(betrothed)) return;
            // Same steps, in the same order, as the original confirmation callback.
            caravan.RemovePawn(betrothed);
            if (caravan.PawnsListForReading.Count == 0) caravan.Destroy();
            if (settlement.Faction != null)
            {
                betrothed.SetFaction(settlement.Faction);
                Messages.Message("RotR_DiplomaticMarriageCaravan_Join".Translate(
                    settlement.Faction.Named("faction"), betrothed.Named("betrothed")), MessageTypeDefOf.NeutralEvent, true);
            }
            settlement.previouslyGeneratedInhabitants.Add(betrothed);
            Find.SignalManager.SendSignal(new Signal((string)signalField.GetValue(comp)));
        }
    }
}
