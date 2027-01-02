using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

// Multifaction: ITab_Storage hides itself for any building not owned by the local faction, so a visiting
// player could not choose which shells an allied mortar may load. Show it for a single selected turret
// owned by another player faction that is not hostile to the local faction, whether or not anyone is
// manning it. Display only; the settings edit is synced like any other.
[HarmonyPatch(typeof(ITab_Storage), nameof(ITab_Storage.IsVisible), MethodType.Getter)]
static class VisitorTurretStorageTabPatch
{
    static void Postfix(ITab_Storage __instance, ref bool __result)
    {
        if (__result || Multiplayer.Client == null) return;
        if (Find.Selector.SingleSelectedObject is not Building_TurretGun { Faction: { IsPlayer: true } owner }) return;
        if (Faction.OfPlayer == null || Faction.OfPlayer.HostileTo(owner)) return;
        __result = __instance.SelStoreSettingsParent?.StorageTabVisible ?? false;
    }
}
