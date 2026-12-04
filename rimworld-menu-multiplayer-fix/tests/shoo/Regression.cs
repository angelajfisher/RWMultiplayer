using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

class Regression
{
    static bool multiplayer, seenHistorical;
    static string seenText;
    static LookTargets seenTargets;
    static MessageTypeDef seenDef;
    static int calls, checks;
    static bool MultiplayerPrefix(ref bool __result) { __result = multiplayer; return false; }
    static bool MessagePrefix(string __0, LookTargets __1, MessageTypeDef __2, bool __3)
    { seenText = __0; seenTargets = __1; seenDef = __2; seenHistorical = __3; calls++; return false; }
    static void Check(bool ok, string name) { if (!ok) throw new Exception(name); checks++; }

    static void Main(string[] args)
    {
        var mod = Assembly.LoadFrom(args[0]);
        var api = Assembly.LoadFrom(args[1]);
        var core = Assembly.LoadFrom(args[2]);
        var shoo = Assembly.LoadFrom(args[3]);
        var patch = mod.GetType("MenuMultiplayerFix.ShooNotificationPatch", true);
        var original = AccessTools.DeclaredMethod(shoo.GetType("Shoo.Designator_Shoo", true), "FinalizeDesignationSucceeded", Type.EmptyTypes);
        var replacement = AccessTools.Method(patch, "ShowWarning");
        var message = AccessTools.Method(typeof(Messages), "Message", new[] { typeof(string), typeof(LookTargets), typeof(MessageTypeDef), typeof(bool) });
        var h = new Harmony("test.shoo.warning");
        h.Patch(original, transpiler: new HarmonyMethod(patch, "Transpiler"));
        var il = PatchProcessor.GetCurrentInstructions(original);
        Check(il.Count(c => Equals(c.operand, replacement)) == 1, "actual Shoo IL must have one replacement");
        Check(!il.Any(c => Equals(c.operand, message)), "actual Shoo IL must have no historical warning call");
        // Reject unknown future IL layouts rather than modifying unrelated calls.
        var transpiler = AccessTools.Method(patch, "Transpiler");
        foreach (int count in new[] { 0, 2 })
        {
            bool rejected = false;
            try { transpiler.Invoke(null, new object[] { Enumerable.Range(0, count).Select(_ => new CodeInstruction(OpCodes.Call, message)).ToList() }); }
            catch (TargetInvocationException e) { rejected = e.InnerException is InvalidOperationException; }
            Check(rejected, "unexpected call count must fail");
        }
        h.Patch(AccessTools.PropertyGetter(api.GetType("Multiplayer.API.MP", true), "IsInMultiplayer"), prefix: new HarmonyMethod(typeof(Regression), "MultiplayerPrefix"));
        h.Patch(message, prefix: new HarmonyMethod(typeof(Regression), "MessagePrefix"));
        var targets = new LookTargets();
        var def = new MessageTypeDef();
        foreach (bool mp in new[] { false, true })
        foreach (bool historical in new[] { false, true })
        {
            multiplayer = mp;
            int before = calls;
            replacement.Invoke(null, new object[] { "dangerous animal", targets, def, historical });
            Check(calls == before + 1 && seenText == "dangerous animal" && ReferenceEquals(seenTargets, targets) && ReferenceEquals(seenDef, def), "warning arguments/visibility retained");
            Check(seenHistorical == (mp ? false : historical), "SP history preserved; MP history disabled");
        }
        // Verify the actual Multiplayer ID patch, rather than simulating its behavior.
        var idPatch = core.GetType("Multiplayer.Client.Patches.NextMessageIdPatch", true);
        var marker = AccessTools.Field(core.GetType("Multiplayer.Client.Patches.MessagesMarker", true), "historical");
        h.Patch(AccessTools.Method(typeof(UniqueIDsManager), "GetNextMessageID"),
            prefix: new HarmonyMethod(idPatch, "Prefix"), postfix: new HarmonyMethod(idPatch, "Postfix"));
        var ids = new UniqueIDsManager();
        marker.SetValue(null, (bool?)true);
        int sharedBefore = ids.GetNextMessageID();
        marker.SetValue(null, (bool?)false);
        int local1 = ids.GetNextMessageID(), local2 = ids.GetNextMessageID();
        marker.SetValue(null, (bool?)true);
        int sharedAfter = ids.GetNextMessageID();
        marker.SetValue(null, null);
        Check(local1 < 0 && local2 < 0 && local1 != local2, "nonhistorical IDs must be local and unique");
        Check(sharedAfter == sharedBefore + 1, "local warnings must not advance shared message counter");
        h.UnpatchAll(h.Id);
        Console.WriteLine("PASS " + checks + " Shoo checks using actual Shoo, Multiplayer, Harmony and game assemblies");
    }
}
