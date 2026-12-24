using System;
using HarmonyLib;
using Verse;

namespace GameplayNiceties;

public sealed class Entry : Mod
{
    public Entry(ModContentPack content) : base(content)
    {
        // Must be in place before defs resolve (mod constructors run before that), not after.
        ArchitectMenu.Install(content);
        LongEventHandler.ExecuteWhenFinished(() =>
        {
            WallTelevisionPatch.Install();
            RestUntilHealedPatch.Install();
            FeedPatientMessagePatch.Install();
            SpikeBarsDoorSupport.Install();
        });
    }
}
