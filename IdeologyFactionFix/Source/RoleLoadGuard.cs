using System;
using HarmonyLib;
using Multiplayer.Client;
using Verse;
using MP = Multiplayer.Client.Multiplayer;

namespace IdeologyFactionFix;

// Loading reconstructs maps and their pawn lists incrementally. Never run a
// destructive role refresh against those transient partial lists. This is a
// load-lifecycle guard, not a local-viewer or catch-up-speed condition.
public static class RoleLoadGuard
{
    [ThreadStatic] private static int depth;
    public static bool Rebuilding => (MP.Client != null || MP.game?.gameComp?.multifaction == true) &&
        (depth > 0 || MP.reloading || (Scribe.mode != LoadSaveMode.Inactive && Scribe.mode != LoadSaveMode.Saving));
    public static void Begin() => depth++;
    public static void End() { if (depth > 0) depth--; }
}

[HarmonyPatch(typeof(RimWorld.Precept_RoleMulti), nameof(RimWorld.Precept_RoleMulti.RecacheActivity))]
static class GuardMultiRoleRefreshDuringGameLoad
{
    [HarmonyPriority(Priority.First)]
    static bool Prefix() => !RoleLoadGuard.Rebuilding;
}

[HarmonyPatch(typeof(Game), nameof(Game.LoadGame))]
static class GuardRoleRefreshDuringGameLoad
{
    [HarmonyPriority(Priority.First)]
    static void Prefix() => RoleLoadGuard.Begin();
    [HarmonyPriority(Priority.Last)]
    static Exception Finalizer(Exception __exception) { RoleLoadGuard.End(); return __exception; }
}
