using System;

namespace Multiplayer.Common;

// Time-weighted samples. The previous observation is held until the next one;
// this is an estimate, especially when a frame stalls or packets arrive late.
public sealed class BacklogCapture
{
    public int Count { get; private set; }
    public int First { get; private set; }
    public int Last { get; private set; }
    public int Min { get; private set; }
    public int Max { get; private set; }
    public double Seconds { get; private set; }
    public double WeightedSteps { get; private set; }
    public double SecondsAt7 { get; private set; }
    public double SecondsAt40 { get; private set; }
    public double SecondsAt90 { get; private set; }
    private double lastTime;
    private bool valid;

    public void Sample(int backlog, double now)
    {
        Advance(now);
        if (Count == 0) First = Min = Max = backlog;
        Min = Math.Min(Min, backlog); Max = Math.Max(Max, backlog);
        Last = backlog; lastTime = now; valid = true; Count++;
    }

    public void End(double now) { Advance(now); valid = false; }
    private void Advance(double now)
    {
        if (!valid) return;
        double elapsed = Math.Max(0, now - lastTime);
        Seconds += elapsed; WeightedSteps += Last * elapsed;
        if (Last >= 7) SecondsAt7 += elapsed;
        if (Last >= 40) SecondsAt40 += elapsed;
        if (Last > 90) SecondsAt90 += elapsed;
        lastTime = now;
    }
}
