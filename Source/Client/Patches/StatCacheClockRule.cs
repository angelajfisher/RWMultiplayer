namespace Multiplayer.Client;

public static class StatCacheClockRule
{
    public static bool CanUseInSimulation(int cachedTick, int currentTick) => cachedTick >= 0 && cachedTick <= currentTick;
}
