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
    // The kidney trader's conversation is opened from a job toil on every peer, and its last
    // "refuse" option sent the quest signal on the clicking client only. When the toil runs in a
    // map context, Multiplayer already turns the dialog into a shared persistent dialog whose
    // clicks are synchronized. Otherwise the dialog lands in the local window stack, and its
    // refusal goes through a synchronized command that sends the quest's own saved signal. The
    // dialog is always created on every peer (persistent dialogs take a shared thing ID, so
    // skipping creation would desync); RotRDialogVisibility only hides it on machines whose
    // player does not own the colony the conversation happened to.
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
            Log.Message("[Upstream Compat Bridge] Kidney trade dialog refusal synchronized.");
        }

        internal static void Prefix(out RotRDialogVisibility.Snapshot __state)
        {
            // Another conversation may already be open on this client: remember what existed so
            // only a dialog created by this call is ever rewritten or hidden.
            __state = MP.IsInMultiplayer ? RotRDialogVisibility.Capture() : null;
        }

        internal static void Postfix(QuestPart __instance, RotRDialogVisibility.Snapshot __state)
        {
            if (__state == null || __instance.quest == null) return;
            // The conversation exists on every peer (shared IDs); only the owning colony's player sees it.
            try { RewriteRefusal(__instance, __state); }
            finally { RotRDialogVisibility.HideNewIfNotMine(__state); }
        }

        static void RewriteRefusal(QuestPart __instance, RotRDialogVisibility.Snapshot __state)
        {
            var window = Find.WindowStack.Windows.OfType<Dialog_NodeTree>().LastOrDefault(w => !__state.windows.Contains(w));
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
}
