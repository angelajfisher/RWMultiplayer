using System;
using IdeologyFactionFix;
using RimWorld;

namespace HarmonyLib { [AttributeUsage(AttributeTargets.Class)] public class HarmonyPatch : Attribute { public HarmonyPatch(Type t, string n) {} } }
namespace Verse { public class DynamicDrawManager { public void DrawDynamicThings() {} } }
namespace RimWorld { public class Ideo {} public class Faction {} }
namespace Multiplayer.Client { public static class Multiplayer { public static bool InInterface; } }
namespace IdeologyFactionFix
{
    public static class ColonyScope
    {
        public static bool Enabled = true;
        public static int Calls, Value;
        public static int Count(Ideo ideo, Faction faction) { Calls++; return Value; }
    }
}
static class Program
{
    static void Check(bool value, string label) { if (!value) throw new Exception(label); Console.WriteLine("PASS " + label); }
    static void Main()
    {
        var ideo = new Ideo(); var faction = new Faction(); var other = new Faction();
        Multiplayer.Client.Multiplayer.InInterface = true;
        ColonyScope.Value = 2;
        RenderFollowerCounts.Begin();
        Check(RenderFollowerCounts.Read(ideo, faction) == 2 && RenderFollowerCounts.Read(ideo, faction) == 2 && ColonyScope.Calls == 1, "one scan per faction and ideology per draw");
        Check(RenderFollowerCounts.Read(ideo, other) == 2 && ColonyScope.Calls == 2, "factions have separate counts");
        RenderFollowerCounts.Begin(); RenderFollowerCounts.End();
        Check(RenderFollowerCounts.Read(ideo, faction) == 2 && ColonyScope.Calls == 2, "nested scopes preserve outer cache");
        ColonyScope.Value = 3; Multiplayer.Client.Multiplayer.InInterface = false;
        Check(RenderFollowerCounts.Read(ideo, faction) == 3 && ColonyScope.Calls == 3, "simulation bypasses and clears render cache");
        Multiplayer.Client.Multiplayer.InInterface = true;
        Check(RenderFollowerCounts.Read(ideo, faction) == 3 && ColonyScope.Calls == 4, "return from simulation sees fresh data");
        ColonyScope.Value = 4; RenderFollowerCounts.Invalidate();
        Check(RenderFollowerCounts.Read(ideo, faction) == 4 && ColonyScope.Calls == 5, "explicit invalidation sees changes");
        RenderFollowerCounts.End(); ColonyScope.Value = 5;
        Check(RenderFollowerCounts.Read(ideo, faction) == 5 && ColonyScope.Calls == 6, "reads outside render do not cache");
        RenderFollowerCounts.Begin(); Check(RenderFollowerCounts.Read(ideo, faction) == 5 && ColonyScope.Calls == 7, "next draw starts fresh"); RenderFollowerCounts.End();
    }
}
