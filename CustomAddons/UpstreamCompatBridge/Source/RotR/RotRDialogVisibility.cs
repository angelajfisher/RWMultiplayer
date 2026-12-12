using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Multiplayer.Client;
using RimWorld;
using Verse;
using MPClient = Multiplayer.Client.Multiplayer;

namespace UpstreamCompatBridge.RotR
{
    // Romance on the Rim opens dialogs from simulation code, so every peer builds them. They must
    // still be BUILT on every peer: in a map context Multiplayer turns a node-tree dialog into a
    // shared persistent dialog that takes a shared thing ID, and skipping that on some peers would
    // desync. So creation is never touched. Only this machine's presentation is filtered, and
    // only when the colony the event happened to is not the one this player controls:
    //  - a dialog that landed in the local window stack is closed again straight away;
    //  - a persistent dialog is left in the shared list (it stays for its owner, and is saved and
    //    synchronized as usual) but this machine is told not to display it.
    // The "hidden" set is local-only: never saved, sent or read by simulation code.
    internal static class RotRDialogVisibility
    {
        internal sealed class Snapshot
        {
            internal List<Window> windows;
            internal HashSet<PersistentDialog> persistent;
        }

        static readonly HashSet<int> hiddenPersistentIds = new();

        internal static void Install(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(WindowStack), nameof(WindowStack.Add), new[] { typeof(Window) }),
                prefix: new HarmonyMethod(typeof(RotRDialogVisibility), nameof(AddPrefix)));
        }

        // True when the colony the event ran for is this player's (or there is no single colony
        // to attribute it to: world ticks, ownerless quests, spectators, single faction games).
        internal static bool ActingColonyIsLocal()
        {
            var game = MPClient.game;
            if (MPClient.Client == null || game?.gameComp?.multifaction != true) return true;
            var acting = Faction.OfPlayer;
            if (acting == null || acting.def?.isPlayer != true || acting == game.worldComp?.spectatorFaction) return true;
            return acting == MPClient.RealPlayerFaction;
        }

        internal static Snapshot Capture() => new Snapshot
        {
            windows = Find.WindowStack.Windows.ToList(),
            persistent = Find.Maps.SelectMany(m => m.MpComp().mapDialogs).ToHashSet()
        };

        // Call after the dialog-opening code ran. Only dialogs it created are ever touched.
        internal static void HideNewIfNotMine(Snapshot before)
        {
            if (before == null || ActingColonyIsLocal()) return;
            foreach (var window in Find.WindowStack.Windows.OfType<Dialog_NodeTree>().Where(w => !before.windows.Contains(w)).ToList())
                Find.WindowStack.TryRemove(window, false);
            foreach (var map in Find.Maps)
                foreach (var dialog in map.MpComp().mapDialogs)
                    if (!before.persistent.Contains(dialog)) hiddenPersistentIds.Add(dialog.id);
        }

        // Multiplayer re-adds a map's first persistent dialog to the window stack every frame while
        // none is open (interface only). Skip the ones this machine should not show. Simulation
        // keeps working as normal: this never runs outside the interface.
        internal static bool AddPrefix(Window window)
        {
            if (hiddenPersistentIds.Count == 0 || !MPClient.InInterface || window is not Dialog_NodeTree tree) return true;
            var session = PersistentDialog.FindDialog(tree);
            return session == null || !hiddenPersistentIds.Contains(session.id);
        }
    }
}
