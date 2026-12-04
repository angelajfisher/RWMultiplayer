using System;

namespace Multiplayer.Common;

// Hold the last valid server-reported value between frame samples.
public sealed class ServerPacingCapture
{
    public int Count { get; private set; }
    public double First { get; private set; }
    public double Last { get; private set; }
    public double Min { get; private set; }
    public double Max { get; private set; }
    public double Seconds { get; private set; }
    public double WeightedMilliseconds { get; private set; }
    private double lastTime;
    private bool valid;

    public void Sample(double milliseconds, double now)
    {
        Advance(now);
        if (double.IsNaN(milliseconds) || double.IsInfinity(milliseconds) || milliseconds <= 0)
        {
            valid = false;
            return;
        }
        if (Count == 0) First = Min = Max = milliseconds;
        Min = Math.Min(Min, milliseconds); Max = Math.Max(Max, milliseconds);
        Last = milliseconds; lastTime = now; valid = true; Count++;
    }

    public void End(double now) { Advance(now); valid = false; }
    private void Advance(double now)
    {
        if (!valid) return;
        double elapsed = Math.Max(0, now - lastTime);
        Seconds += elapsed; WeightedMilliseconds += Last * elapsed; lastTime = now;
    }
}
