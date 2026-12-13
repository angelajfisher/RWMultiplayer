using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace UpstreamCompatBridge.RotR
{
    // Romance on the Rim quests keep their map in fields named "map" or name no colony target at
    // all (an outbound marriage only references the other faction's settlement), so Quest Faction
    // Fix finds no owner and treats the offer as public: both players saw and could act on each
    // other's orphan lovers and marriages. When such a quest is created, the colony whose context
    // generated it is handed to Multifaction Compatibility as the owner. Without Multifaction Compatibility there is
    // no ownership concept to feed, and this does nothing.
    internal static class QuestOwnerClaimPatch
    {
        static MethodInfo claim;

        internal static void Install(Harmony harmony)
        {
            var memory = AccessTools.TypeByName("MultifactionCompat.QuestOwnerMemory");
            if (memory == null) return;
            claim = AccessTools.DeclaredMethod(memory, "Claim", new[] { typeof(Quest), typeof(Faction) });
            if (claim == null)
                throw new InvalidOperationException("Multifaction Compatibility has no owner claim API; update it.");
            // Postfix: Multifaction Compatibility's own creation hook runs first and finds no owner.
            harmony.Patch(AccessTools.DeclaredMethod(typeof(QuestManager), nameof(QuestManager.Add)),
                postfix: new HarmonyMethod(typeof(QuestOwnerClaimPatch), nameof(Postfix)));
            Log.Message("[Upstream Compat Bridge] Romance on the Rim quests are claimed by the colony that generated them.");
        }

        internal static void Postfix(Quest quest)
        {
            if (quest?.root?.defName == null || !quest.root.defName.StartsWith("RotR_Quest_", StringComparison.Ordinal)) return;
            claim.Invoke(null, new object[] { quest, Faction.OfPlayer });
        }
    }
}
