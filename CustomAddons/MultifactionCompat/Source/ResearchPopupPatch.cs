using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;
using Verse.Sound;

namespace MultifactionCompat
{
    internal static class ResearchPopupPatch
    {
        internal static readonly MethodInfo Add = AccessTools.Method(typeof(WindowStack), nameof(WindowStack.Add),
            new[] { typeof(Window) });
        internal static readonly MethodInfo Play = AccessTools.Method(typeof(SoundStarter), nameof(SoundStarter.PlayOneShotOnCamera),
            new[] { typeof(SoundDef), typeof(Map) });

        internal static void Install(Harmony harmony)
        {
            var type = AccessTools.TypeByName("TriumphantResearch.ResearchManager_FinishProject_Patch");
            if (type == null) return;
            var original = AccessTools.DeclaredMethod(type, "Prefix");
            if (original == null || !original.IsStatic || Add == null || Play == null)
                throw new InvalidOperationException("Unsupported Triumphant Research completion signature.");
            harmony.Patch(original, transpiler: new HarmonyMethod(typeof(ResearchPopupPatch), nameof(Transpiler)));
            Log.Message("[MP Multifaction Compat] Triumphant Research popup and sound limited to the researching faction in multiplayer.");
        }

        // Only the local window and sound are replaced. The rest of the original
        // prefix changes doCompletionDialog/doCompletionLetter, which control
        // shared letters and dialogs and so must run identically on every peer.
        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var codes = instructions.ToList();
            Replace(codes, Add, nameof(AddWindow));
            Replace(codes, Play, nameof(PlaySound));
            return codes;
        }

        private static void Replace(List<CodeInstruction> codes, MethodInfo target, string replacement)
        {
            var calls = codes.Where(c => (c.opcode == OpCodes.Call || c.opcode == OpCodes.Callvirt) && Equals(c.operand, target)).ToList();
            if (calls.Count != 1)
                throw new InvalidOperationException("Expected exactly one Triumphant Research " + target.Name + " call; found " + calls.Count);
            calls[0].opcode = OpCodes.Call;
            calls[0].operand = AccessTools.Method(typeof(ResearchPopupPatch), replacement);
        }

        // During FinishProject, Faction.OfPlayer is the researching faction.
        private static bool ViewerResearched() => !MP.IsInMultiplayer || Faction.OfPlayer == MP.RealPlayerFaction;

        internal static void AddWindow(WindowStack stack, Window window)
        {
            if (ViewerResearched()) stack.Add(window);
        }

        internal static void PlaySound(SoundDef sound, Map map)
        {
            if (ViewerResearched()) sound.PlayOneShotOnCamera(map);
        }
    }
}
