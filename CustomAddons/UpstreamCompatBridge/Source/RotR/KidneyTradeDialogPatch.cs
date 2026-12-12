using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace UpstreamCompatBridge.RotR
{
    // The kidney trader's conversation is opened from a job toil, which runs on every peer, so
    // every player got the dialog; its last "refuse" option then sent the quest signal on the
    // clicking client only. Now only the colony whose pawn is talking sees the dialog, and the
    // refusal goes through a synchronized command that sends the quest's own saved signal.
    internal static class KidneyTradeDialogPatch
    {
        static Type chatType;
        static FieldInfo signals, nodeField;

        internal static void Install(Harmony harmony)
        {
            chatType = AccessTools.TypeByName("RomanceOnTheRim.QuestPart_KidneyTrade_Chat");
            if (chatType == null) return;
            var show = AccessTools.DeclaredMethod(chatType, "ShowDialogue", Type.EmptyTypes);
            signals = AccessTools.Field(AccessTools.TypeByName("RomanceOnTheRim.QuestPart_Dialogue"), "signals");
            nodeField = AccessTools.Field(typeof(Dialog_NodeTree), "curNode");
            if (show == null || signals?.FieldType != typeof(List<string>) || nodeField?.FieldType != typeof(DiaNode))
                throw new InvalidOperationException("Unsupported Romance on the Rim kidney trade dialog.");
            MP.RegisterSyncMethod(typeof(KidneyTradeDialogPatch), nameof(Refuse));
            harmony.Patch(show,
                prefix: new HarmonyMethod(typeof(KidneyTradeDialogPatch), nameof(Prefix)) { priority = Priority.First },
                postfix: new HarmonyMethod(typeof(KidneyTradeDialogPatch), nameof(Postfix)));
            Log.Message("[Upstream Compat Bridge] Kidney trade dialog synchronized and limited to the talking colony.");
        }

        internal static bool Prefix(out List<Window> __state)
        {
            // Harmony still runs the postfix when this returns false, and another conversation may
            // already be open on this client: remember what was open so only a dialog created by
            // this call is ever rewritten.
            __state = Find.WindowStack.Windows.ToList();
            return RotRVisibility.IsLocalColonyContext();
        }

        internal static void Postfix(QuestPart __instance, List<Window> __state)
        {
            if (!MP.IsInMultiplayer || __instance.quest == null) return;
            var window = Find.WindowStack.Windows.OfType<Dialog_NodeTree>().LastOrDefault(w => !__state.Contains(w));
            if (window == null) return;
            // The only option in the conversation that has an action is the final refusal.
            int questId = __instance.quest.id;
            var seen = new HashSet<DiaNode>();
            var queue = new Queue<DiaNode>();
            queue.Enqueue((DiaNode)nodeField.GetValue(window));
            while (queue.Count > 0)
            {
                var node = queue.Dequeue();
                if (node == null || !seen.Add(node)) continue;
                foreach (var option in node.options)
                {
                    if (option.action != null) option.action = () => Refuse(questId);
                    if (option.link != null) queue.Enqueue(option.link);
                }
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Refuse(int questId)
        {
            if (!MP.IsInMultiplayer || !MP.IsExecutingSyncCommand) return;
            var quest = Find.QuestManager.QuestsListForReading.FirstOrDefault(q => q.id == questId);
            if (quest == null || quest.State != QuestState.Ongoing) return;
            foreach (var part in quest.PartsListForReading)
            {
                if (!chatType.IsInstanceOfType(part)) continue;
                var list = (List<string>)signals.GetValue(part);
                if (list != null && list.Count > 1) Find.SignalManager.SendSignal(new Signal(list[1]));
                return;
            }
        }
    }

    internal static class RotRVisibility
    {
        // True when popups/dialogs raised from simulation code should show on this machine.
        // In multifaction games simulation runs in the acting colony's faction context; only
        // that colony's player should get the popup. Outside a colony context (world ticks,
        // quests with no recorded owner) nothing is suppressed.
        internal static bool IsLocalColonyContext()
        {
            var mp = Multiplayer.Client.Multiplayer.game;
            if (Multiplayer.Client.Multiplayer.Client == null || mp?.gameComp?.multifaction != true) return true;
            var acting = Faction.OfPlayer;
            if (acting == null || acting.def?.isPlayer != true || acting == mp.worldComp?.spectatorFaction) return true;
            return acting == Multiplayer.Client.Multiplayer.RealPlayerFaction;
        }
    }
}
