using System;
using HarmonyLib;
using Multiplayer.API;
using Verse;

namespace UpstreamCompatBridge;

// Multiplayer Compatibility's Vanilla Expanded Framework patch tries to register a lambda
// inside "AnimalBehaviours.Pawn_GetGizmos_Patch.Postfix" for multiplayer sync, but that type no
// longer exists - VEF restructured animal gizmos behind the PawnGizmoProvider interface, and the
// gizmo logic that type used to own now lives on the individual comps themselves:
//   - CompDestroyThisItem's two gizmos assign their action as a direct method reference
//     (not a lambda), so Multiplayer Compatibility's separate RegisterSyncMethod calls for
//     SetObjectForDestruction/CancelObjectForDestruction already cover them untouched.
//   - CompDieAndChangeIntoOtherDef.GetGizmos() has exactly one lambda (ordinal 0) that calls the
//     already-registered ChangeDef sync method. This is the one gap Multiplayer Compatibility's
//     broken call used to cover and no longer does.
// This registers that one lambda directly through the public Multiplayer API, so a mod-settings
// click on that gizmo is actually synced instead of only running on whichever peer clicked it.
// Expected to be resolved once Multiplayer Compatibility ships a matching update, like the other
// fixes in this bridge.
internal static class AnimalBehaviourGizmoSyncFix
{
    internal static bool RequiresUpstreamFix { get; private set; }

    internal static void InstallIfNeeded()
    {
        try
        {
            // Multiplayer Compatibility's own target type for this patch; if it exists, its
            // patch should work as originally written and we'd be registering a duplicate.
            if (AccessTools.TypeByName("AnimalBehaviours.Pawn_GetGizmos_Patch") != null)
                return;

            var compType = AccessTools.TypeByName("VEF.AnimalBehaviours.CompDieAndChangeIntoOtherDef");
            if (compType == null) return;

            var getGizmos = AccessTools.DeclaredMethod(compType, "GetGizmos");
            if (getGizmos == null)
                throw new MissingMethodException("VEF.AnimalBehaviours.CompDieAndChangeIntoOtherDef.GetGizmos changed");

            RequiresUpstreamFix = true;
            MP.RegisterSyncMethodLambda(compType, "GetGizmos", 0);

            Log.Message("[Upstream Compat Bridge] Registered VEF's CompDieAndChangeIntoOtherDef gizmo for multiplayer sync; Multiplayer Compatibility's own Animal Behaviour patch targets a type VEF removed.");
        }
        catch (Exception e)
        {
            Log.Error("[Upstream Compat Bridge] Could not register the Animal Behaviour gizmo sync fix: " + e);
        }
    }
}
