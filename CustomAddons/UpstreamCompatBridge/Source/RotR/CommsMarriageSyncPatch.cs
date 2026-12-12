using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace UpstreamCompatBridge.RotR
{
    // The comms-console "request/offer a diplomatic marriage" options generated a quest,
    // changed goodwill and wrote the cooldown from the dialog button, on the clicking client
    // only. The button now sends faction + negotiator through a synchronized command; every
    // peer rebuilds the option from shared state (re-checking cooldown and availability) and
    // runs the original action.
    internal static class CommsMarriageSyncPatch
    {
        static MethodInfo request, offer;

        internal static void Install(Harmony harmony)
        {
            var type = AccessTools.TypeByName("RomanceOnTheRim.RequestDiplomaticMarriageFromComms");
            if (type == null) return;
            var args = new[] { typeof(Faction), typeof(Pawn) };
            request = AccessTools.DeclaredMethod(type, "RequestDiplomaticMarriage", args);
            offer = AccessTools.DeclaredMethod(type, "OfferDiplomaticMarriage", args);
            if (request?.ReturnType != typeof(DiaOption) || offer?.ReturnType != typeof(DiaOption))
                throw new InvalidOperationException("Unsupported Romance on the Rim comms console options.");
            MP.RegisterSyncMethod(typeof(CommsMarriageSyncPatch), nameof(Run))
                .SetContext(SyncContext.CurrentMap).CancelIfAnyArgNull();
            harmony.Patch(request, postfix: new HarmonyMethod(typeof(CommsMarriageSyncPatch), nameof(RequestPostfix)));
            harmony.Patch(offer, postfix: new HarmonyMethod(typeof(CommsMarriageSyncPatch), nameof(OfferPostfix)));
            Log.Message("[Upstream Compat Bridge] Comms console diplomatic marriage options synchronized.");
        }

        internal static void RequestPostfix(Faction faction, Pawn negotiator, DiaOption __result) =>
            Wrap(__result, faction, negotiator, false);

        internal static void OfferPostfix(Faction faction, Pawn negotiator, DiaOption __result) =>
            Wrap(__result, faction, negotiator, true);

        static void Wrap(DiaOption option, Faction faction, Pawn negotiator, bool isOffer)
        {
            // While the command executes, Run rebuilds the option itself: leave that copy untouched.
            if (!MP.IsInMultiplayer || MP.IsExecutingSyncCommand) return;
            if (option == null || option.disabled || option.action == null) return;
            option.action = () => Run(faction, negotiator, isOffer);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Run(Faction faction, Pawn negotiator, bool isOffer)
        {
            if (!MP.IsInMultiplayer || !MP.IsExecutingSyncCommand) return;
            var option = (DiaOption)(isOffer ? offer : request).Invoke(null, new object[] { faction, negotiator });
            if (option == null || option.disabled || option.action == null) return;
            option.action();
        }
    }
}
