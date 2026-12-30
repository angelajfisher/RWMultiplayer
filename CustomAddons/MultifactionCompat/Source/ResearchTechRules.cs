using System;

namespace MultifactionCompat;

// Tech Advancing's A and B rules, using one faction's own research counts.
internal static class ResearchTechRules
{
    internal static int Level(int[] total, int[] finished, int baseLevel, int offsetA, int offsetB, int thresholdPercent)
    {
        int maximumPresent = 0, lowestUnfinished = int.MaxValue, highestAboveThreshold = 0;
        for (int level = 0; level < total.Length; level++)
        {
            if (total[level] > 0) maximumPresent = level;
            if (total[level] - finished[level] > 0) lowestUnfinished = Math.Min(lowestUnfinished, level);
            if (total[level] > 0 && (float)finished[level] / total[level] > thresholdPercent / 100f)
                highestAboveThreshold = level;
        }
        if (lowestUnfinished == int.MaxValue) lowestUnfinished = maximumPresent + 1;
        int a = Math.Max(0, Math.Min(7, lowestUnfinished - 1 + offsetA));
        int b = Math.Max(0, Math.Min(7, highestAboveThreshold + offsetB));
        return Math.Max(baseLevel, Math.Max(a, b));
    }
}
