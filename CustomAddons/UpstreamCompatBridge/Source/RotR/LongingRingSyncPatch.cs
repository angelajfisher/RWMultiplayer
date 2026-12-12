using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace UpstreamCompatBridge.RotR
{
    // The Longing Ring's teleport gizmo moved the wearer and set the ring cooldown straight
    // from the button, on the clicking client only. The button now sends the wearer through a
    // synchronized command, and the ring's own validity check and teleport run on every peer.
    internal static class LongingRingSyncPatch
    {
        static Type ringType;
        static MethodInfo teleport, disabledReason;

        internal static void Install(Harmony harmony)
        {
            ringType = AccessTools.TypeByName("RomanceOnTheRim.LongingRing");
            if (ringType == null) return;
            var gizmos = AccessTools.DeclaredMethod(ringType, "GetWornGizmos", Type.EmptyTypes);
            teleport = AccessTools.DeclaredMethod(ringType, "Teleport", Type.EmptyTypes);
            disabledReason = AccessTools.DeclaredMethod(ringType, "GetDisabledReason", Type.EmptyTypes);
            if (gizmos == null || teleport == null || disabledReason?.ReturnType != typeof(string))
                throw new InvalidOperationException("Unsupported Romance on the Rim Longing Ring signature.");
            MP.RegisterSyncMethod(typeof(LongingRingSyncPatch), nameof(Teleport))
                .SetContext(SyncContext.CurrentMap).CancelIfAnyArgNull();
            harmony.Patch(gizmos, postfix: new HarmonyMethod(typeof(LongingRingSyncPatch), nameof(GizmosPostfix)));
            Log.Message("[Upstream Compat Bridge] Longing Ring teleport synchronized.");
        }

        internal static void GizmosPostfix(Apparel __instance, ref IEnumerable<Gizmo> __result)
        {
            if (!MP.IsInMultiplayer) return;
            __result = Wrap(__instance.Wearer, __result);
        }

        static IEnumerable<Gizmo> Wrap(Pawn wearer, IEnumerable<Gizmo> original)
        {
            foreach (var gizmo in original)
            {
                var action = AccessTools.Field(gizmo.GetType(), "action");
                if (action != null && action.FieldType == typeof(Action))
                    action.SetValue(gizmo, (Action)(() => Teleport(wearer)));
                yield return gizmo;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Teleport(Pawn wearer)
        {
            if (!MP.IsInMultiplayer || !MP.IsExecutingSyncCommand) return;
            if (wearer.apparel == null || !wearer.Spawned) return;
            foreach (var worn in wearer.apparel.WornApparel)
            {
                if (!ringType.IsInstanceOfType(worn)) continue;
                // Re-validate on every peer: cooldown, linked lover and linked ring.
                if (!string.IsNullOrEmpty((string)disabledReason.Invoke(worn, null))) return;
                teleport.Invoke(worn, null);
                return;
            }
        }
    }
}
