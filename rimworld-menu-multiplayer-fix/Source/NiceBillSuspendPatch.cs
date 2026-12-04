using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace MenuMultiplayerFix
{
    internal static class NiceBillSuspendPatch
    {
        static MethodInfo original;
        internal static void Install(Harmony h)
        {
            var type=AccessTools.TypeByName("NiceBillTab.TabBillsDrawer");
            if(type==null) return;
            original=AccessTools.DeclaredMethod(type,"SuspendBill",new[] { typeof(Bill),typeof(bool) });
            if(original==null || !original.IsStatic || original.ReturnType!=typeof(void))
                throw new InvalidOperationException("Unsupported Nice Bill Tab suspend method.");
            var callers=FindCallers(type);
            if(callers.Count==0) throw new InvalidOperationException("Nice Bill Tab suspend controls not found.");
            // MP's Bill serializer carries its owning bill giver and stable loadID.
            MP.RegisterSyncMethod(typeof(NiceBillSuspendPatch),nameof(SetSuspended))
                .SetContext(SyncContext.CurrentMap).CancelIfAnyArgNull();
            PatchControls(h,callers);
            Log.Message("[MenuMultiplayerFix] Nice Bill Tab suspend/resume synchronized ("+callers.Count+" UI callers).");
        }
        static List<MethodInfo> FindCallers(Type type)
        {
            var result=new List<MethodInfo>();
            foreach(var m in AccessTools.GetDeclaredMethods(type))
                if(m.GetMethodBody()!=null && PatchProcessor.GetOriginalInstructions(m).Any(i=>i.Calls(original))) result.Add(m);
            return result;
        }
        internal static void PatchControls(Harmony h,List<MethodInfo> callers)
        {
            // Rebuild the actual UI callers: the original two-argument setter is
            // small enough for Mono to have inlined it before it was patched.
            foreach(var m in callers) h.Patch(m,transpiler:new HarmonyMethod(typeof(NiceBillSuspendPatch),nameof(Transpiler)));
            h.Patch(original,prefix:new HarmonyMethod(typeof(NiceBillSuspendPatch),nameof(BeforeOriginal)));
        }
        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code=new List<CodeInstruction>(instructions);int count=0;
            var replacement=AccessTools.Method(typeof(NiceBillSuspendPatch),nameof(SetSuspended));
            foreach(var i in code) if(i.Calls(original)) { i.opcode=OpCodes.Call;i.operand=replacement;count++; }
            if(count==0) throw new InvalidOperationException("Nice Bill Tab suspend call no longer present.");
            return code;
        }
        static bool BeforeOriginal(Bill __0,bool __1)
        {
            if(!MP.IsInMultiplayer) return true;
            SetSuspended(__0,__1); return false;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void SetSuspended(Bill bill,bool suspended)
        {
            if(bill==null) return;
            if(MP.IsInMultiplayer)
            {
                // Calls from UI must go through MP's queue, never mutate locally.
                if(!MP.IsExecutingSyncCommand || bill.deleted || bill.billStack==null || !bill.billStack.Bills.Contains(bill)) return;
                var giver=bill.billStack.billGiver as Thing;
                if(giver==null || !giver.Spawned || giver.Destroyed || giver.Map!=Find.CurrentMap) return;
            }
            // Explicit desired state makes duplicate/replayed clicks idempotent.
            bill.suspended=suspended;
        }
    }
}
