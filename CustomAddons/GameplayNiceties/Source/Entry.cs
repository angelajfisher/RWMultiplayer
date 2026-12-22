using System;
using HarmonyLib;
using Verse;

namespace GameplayNiceties;

public sealed class Entry : Mod
{
    public Entry(ModContentPack content) : base(content)
    {
        LongEventHandler.ExecuteWhenFinished(() =>
        {
            WallTelevisionPatch.Install();
            RestUntilHealedPatch.Install();
            SpikeBarsDoorSupport.Install();
        });
    }
}
