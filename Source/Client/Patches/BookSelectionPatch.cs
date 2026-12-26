#if RW17
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace Multiplayer.Client;

// Bookcase enumeration can differ after reload; random indexes must refer to the same book.
[HarmonyPatch(typeof(BookUtility), nameof(BookUtility.TryGetRandomBookToRead))]
static class BookSelectionPatch
{
    static readonly MethodInfo RandomElement = typeof(GenCollection).GetMethods()
        .Single(m => m.Name == nameof(GenCollection.RandomElement) && m.IsGenericMethodDefinition &&
            m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType.IsGenericType &&
            m.GetParameters()[0].ParameterType.GetGenericTypeDefinition() == typeof(IEnumerable<>))
        .MakeGenericMethod(typeof(Thing));
    static readonly MethodInfo Replacement = AccessTools.Method(typeof(BookSelectionPatch), nameof(Select));

    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var list = instructions.ToList();
        int count = 0;
        foreach (var instruction in list)
        {
            if (!instruction.Calls(RandomElement)) continue;
            instruction.opcode = OpCodes.Call;
            instruction.operand = Replacement;
            count++;
        }
        if (count != 2)
            throw new System.InvalidOperationException($"Expected two book selection calls, found {count}.");
        return list;
    }

    static Thing Select(IEnumerable<Thing> candidates)
    {
        if (Multiplayer.Client == null)
            return GenCollection.RandomElement(candidates);
        return GenCollection.RandomElement(BookSelectionOrder.Order(candidates, thing => thing.thingIDNumber));
    }
}
#endif
