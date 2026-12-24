using System;
using System.Reflection;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace Desynctegrator
{
    // Assign Animal Food (nercury.AssignAnimalFood) keeps two kinds of state that feed the simulation
    // but were never made multiplayer-safe:
    //  1. Per-pawn caravan and tamer food-policy slots. Its table dropdowns write the ids straight onto
    //     the pawn on the clicking machine only, and the tamer slot decides which food a taming job
    //     accepts. The write is rerouted through a Multiplayer sync command.
    //  2. "Let plant food reach sick patients", a per-machine mod setting that changes whether a
    //     feeding job exists. While a multiplayer session runs, every peer uses one shared value
    //     (kept in the save, set by the host) while the mod's two feed-patient hooks run; each
    //     player's own saved setting is put back afterwards.
    internal static class AssignAnimalFoodSync
    {
        internal static bool Available;

        static Type compType;
        static FieldInfo caravanId, tamerId, plantSetting;
        static PropertyInfo slotProperty;
        static FieldInfo settingsHolder;

        // Hooks may nest (HasJobOnThing can lead into JobOnThing); only the outermost swaps and restores.
        [ThreadStatic] static int swapDepth;
        [ThreadStatic] static bool localValue;

        internal static void Install(Harmony h)
        {
            compType = AccessTools.TypeByName("AssignAnimalFood.CompPawnFoodPolicies");
            var slotBase = AccessTools.TypeByName("AssignAnimalFood.PawnColumnWorker_PolicySlotBase");
            var settingsType = AccessTools.TypeByName("AssignAnimalFood.ThisModSettings");
            var modType = AccessTools.TypeByName("AssignAnimalFood.AssignAnimalFoodMod");
            if (compType == null || slotBase == null || settingsType == null || modType == null) return;

            caravanId = Need(AccessTools.Field(compType, "caravanPolicyId"), "caravanPolicyId");
            tamerId = Need(AccessTools.Field(compType, "tamerPolicyId"), "tamerPolicyId");
            slotProperty = Need(AccessTools.Property(slotBase, "Slot"), "Slot");
            plantSetting = Need(AccessTools.Field(settingsType, "letPlantFoodReachSick"), "letPlantFoodReachSick");
            settingsHolder = Need(AccessTools.Field(modType, "Settings"), "AssignAnimalFoodMod.Settings");
            var setId = Need(AccessTools.Method(slotBase, "SetId"), "SetId");
            var hasJob = Need(AccessTools.Method(typeof(WorkGiver_FeedPatient), "HasJobOnThing"), "HasJobOnThing");
            var jobOn = Need(AccessTools.Method(typeof(WorkGiver_FeedPatient), "JobOnThing"), "JobOnThing");

            MP.RegisterSyncMethod(typeof(AssignAnimalFoodSync), nameof(SetSlotSynced)).CancelIfAnyArgNull();
            MP.RegisterSyncMethod(typeof(AssignAnimalFoodSync), nameof(ApplyHostPlantSetting));

            h.Patch(setId, prefix: new HarmonyMethod(typeof(AssignAnimalFoodSync), nameof(SetIdPrefix)) { priority = Priority.First });
            foreach (var m in new[] { hasJob, jobOn })
                h.Patch(m,
                    prefix: new HarmonyMethod(typeof(AssignAnimalFoodSync), nameof(BeginSharedSetting)) { priority = Priority.First },
                    finalizer: new HarmonyMethod(typeof(AssignAnimalFoodSync), nameof(EndSharedSetting)) { priority = Priority.Last });
            Available = true;
            Log.Message("[Desynctegrator] Assign Animal Food policy slots and plant-food setting synchronized.");
        }

        static T Need<T>(T member, string name) where T : class =>
            member ?? throw new InvalidOperationException("Unsupported Assign Animal Food member: " + name);

        // ---- 1. policy slots -------------------------------------------------------------------

        // Only a change the player made in the interface is rerouted; sync commands, ticks and loads
        // see InInterface == false and run the original code.
        static bool SetIdPrefix(object __instance, Pawn pawn, int id)
        {
            if (!MP.IsInMultiplayer || !MP.InInterface) return true;
            SetSlotSynced(pawn, Convert.ToInt32(slotProperty.GetValue(__instance)) == 1, id);
            return false;
        }

        // tamer == false is the caravan slot (SlotKind.Caravan = 0), true the tamer slot (SlotKind.Tamer = 1).
        static void SetSlotSynced(Pawn pawn, bool tamer, int id)
        {
            ThingComp comp = null;
            foreach (var c in pawn.AllComps)
                if (c.GetType() == compType) { comp = c; break; }
            if (comp == null) return;
            (tamer ? tamerId : caravanId).SetValue(comp, id);
        }

        // ---- 2. shared plant-food setting -------------------------------------------------------

        static bool Shared => MP.IsInMultiplayer && Current.Game?.GetComponent<AssignAnimalFoodSharedComponent>() != null;

        static void BeginSharedSetting()
        {
            if (!Shared) return;
            var settings = settingsHolder.GetValue(null);
            if (settings == null) return;
            if (swapDepth++ == 0)
            {
                localValue = (bool)plantSetting.GetValue(settings);
                plantSetting.SetValue(settings, Current.Game.GetComponent<AssignAnimalFoodSharedComponent>().letPlantFoodReachSick);
            }
        }

        static void EndSharedSetting()
        {
            if (swapDepth == 0) return;
            if (--swapDepth > 0) return;
            var settings = settingsHolder.GetValue(null);
            if (settings != null) plantSetting.SetValue(settings, localValue);
        }

        internal static bool ReadLocalPlantSetting()
        {
            var settings = settingsHolder.GetValue(null);
            return settings == null || (bool)plantSetting.GetValue(settings);
        }

        public static void ApplyHostPlantSetting(bool value)
        {
            var comp = Current.Game?.GetComponent<AssignAnimalFoodSharedComponent>();
            if (comp == null) return;
            comp.letPlantFoodReachSick = value;
            comp.pending = null;
        }
    }

    // Holds the plant-food value every peer uses in multiplayer. It is saved with the game, so a
    // joining player receives it in the snapshot instead of using their own setting.
    public sealed class AssignAnimalFoodSharedComponent : GameComponent
    {
        internal bool letPlantFoodReachSick = true;
        internal bool? pending;
        int frame;

        public AssignAnimalFoodSharedComponent(Game game) { }

        public override void ExposeData()
        {
            if (!AssignAnimalFoodSync.Available) return;
            Scribe_Values.Look(ref letPlantFoodReachSick, "letPlantFoodReachSick", true);
        }

        public override void GameComponentUpdate()
        {
            if (!AssignAnimalFoodSync.Available || !MP.IsInMultiplayer || !MP.IsHosting || ++frame % 30 != 0) return;
            bool local = AssignAnimalFoodSync.ReadLocalPlantSetting();
            if (local == letPlantFoodReachSick || pending == local) return;
            pending = local;
            AssignAnimalFoodSync.ApplyHostPlantSetting(local);
        }
    }
}
