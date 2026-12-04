using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using MenuMultiplayerFix;

namespace Verse { public class Thing { public string Label; public bool OtherComponentsAllow = true; } }
namespace Multiplayer.API { public static class MP { public static bool IsInMultiplayer; } }
namespace WhatsTodaysMenu
{
    // Minimal reproduction of the installed component's UI-dependent branch.
    public class CompTodaysMenu
    {
        public bool InitializedByUI;
        public string MenuName;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public bool AllowStackWith(Verse.Thing other)
        { return !InitializedByUI || MenuName == other.Label; }
    }
}
class Regression
{
    static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
    static bool PatchedComponent(WhatsTodaysMenu.CompTodaysMenu menu, Verse.Thing other)
    { bool result = false; return MenuStackPatch.Prefix(ref result) ? menu.AllowStackWith(other) : result; }
    static bool OuterStackCheck(WhatsTodaysMenu.CompTodaysMenu menu, Verse.Thing other)
    { return PatchedComponent(menu, other) && other.OtherComponentsAllow; }
    static void Main()
    {
        var host = new WhatsTodaysMenu.CompTodaysMenu();
        var client = new WhatsTodaysMenu.CompTodaysMenu { InitializedByUI = true, MenuName = "berries pie" };
        var meal = new Verse.Thing { Label = "popcorn" };
        Assert(host.AllowStackWith(meal) && !client.AllowStackWith(meal), "Original desync not reproduced");
        // Exercise the actual production prefix; injection requires RimWorld Mono.
        Multiplayer.API.MP.IsInMultiplayer = true;
        Assert(OuterStackCheck(host, meal) && OuterStackCheck(client, meal), "Patched multiplayer decisions disagree");
        client.MenuName = "localized name";
        Assert(OuterStackCheck(client, meal), "Presentation language affects patched decision");
        meal.OtherComponentsAllow = false;
        Assert(!OuterStackCheck(host, meal) && !OuterStackCheck(client, meal), "Other component restriction lost");
        Multiplayer.API.MP.IsInMultiplayer = false;
        Assert(PatchedComponent(host, meal) && !PatchedComponent(client, meal), "Single-player behavior changed");
        Console.WriteLine("PASS: original divergence reproduced; production prefix policy fixes modeled multiplayer case, ignores UI/language state, preserves other rejection and single-player behavior.");
    }
}
