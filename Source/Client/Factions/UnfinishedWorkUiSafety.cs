#if RW17
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

// These vanilla getters lazily clear shared references. Drawing one player's UI
// must not change bill or unfinished-item state on only that player's machine.
[HarmonyPatch(typeof(Bill_ProductionWithUft), nameof(Bill_ProductionWithUft.BoundWorker), MethodType.Getter)]
static class BoundWorkerUiSafety
{
    static void Prefix(UnfinishedThing ___boundUftInt, out UnfinishedThing __state)
    {
        __state = Multiplayer.InInterface ? ___boundUftInt : null;
    }

    static void Finalizer(ref UnfinishedThing ___boundUftInt, UnfinishedThing __state)
    {
        if (__state != null)
            ___boundUftInt = __state;
    }
}

[HarmonyPatch(typeof(UnfinishedThing), nameof(UnfinishedThing.BoundBill), MethodType.Getter)]
static class BoundBillUiSafety
{
    static void Prefix(Bill_ProductionWithUft ___boundBillInt, out Bill_ProductionWithUft __state)
    {
        __state = Multiplayer.InInterface ? ___boundBillInt : null;
    }

    static void Finalizer(ref Bill_ProductionWithUft ___boundBillInt, Bill_ProductionWithUft __state)
    {
        if (__state != null)
            ___boundBillInt = __state;
    }
}
#endif
