using System;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace Desynctegrator
{
    // Nice Bill Tab changes these fields outside vanilla Bill.DoInterface, so the
    // usual Multiplayer watches never see its plus/minus controls.
    internal static class NiceBillCountPatch
    {
        internal static void Install(Harmony harmony)
        {
            var type = AccessTools.TypeByName("NiceBillTab.TabBillsDrawer");
            if (type == null) return;
            var draw = AccessTools.DeclaredMethod(type, "DrawBillPreview");
            var plus = AccessTools.DeclaredMethod(type, "PlusAction", new[] { typeof(Bill_Production), typeof(RecipeDef) });
            var minus = AccessTools.DeclaredMethod(type, "MinusAction", new[] { typeof(Bill_Production), typeof(RecipeDef) });
            if (draw == null || plus == null || minus == null || !draw.IsStatic)
                throw new InvalidOperationException("Unsupported Nice Bill Tab count controls.");
            harmony.Patch(draw,
                prefix: new HarmonyMethod(typeof(NiceBillCountPatch), nameof(Begin)) { priority = Priority.First },
                finalizer: new HarmonyMethod(typeof(NiceBillCountPatch), nameof(End)) { priority = Priority.Last });
            Log.Message("[Desynctegrator] Nice Bill Tab production count controls synchronized.");
        }

        static void Begin(Bill bill, out bool __state)
        {
            __state = false;
            if (!MP.IsInMultiplayer || !MP.InInterface || !(bill is Bill_Production production)) return;
            MP.WatchBegin();
            __state = true;
            try
            {
                // Use the core fork's existing buffered bill fields, including the
                // linked unpause threshold and Forever -> RepeatCount change. Core
                // fields use an empty instance path, hence the double slash.
                MP.Watch(typeof(Bill_Production) + "//" + nameof(Bill_Production.repeatMode), production);
                MP.Watch(typeof(Bill_Production) + "//" + nameof(Bill_Production.repeatCount), production);
                MP.Watch(typeof(Bill_Production) + "//" + nameof(Bill_Production.targetCount), production);
                MP.Watch(typeof(Bill_Production) + "//" + nameof(Bill_Production.unpauseWhenYouHave), production);
            }
            catch
            {
                MP.WatchEnd();
                __state = false;
                throw;
            }
        }

        static Exception End(Exception __exception, bool __state)
        {
            if (__state) MP.WatchEnd();
            return __exception;
        }
    }
}
