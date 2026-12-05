using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Verse;

namespace Multiplayer.Client.Desyncs;

// CoreCLR has no MonoMethod/unwinder API. The captured IDs are process-local
// and are used only to intern and display frames, never for peer comparison.
internal static class ManagedStackTracing
{
    private const int MaxMethods = 32768;
    private static readonly Dictionary<MethodBase, long> ids = new();
    private static readonly List<string> names = new() { "<unavailable>" };
    private static bool warned;
    private static int simulationThreadId;

    internal static void Initialize() => simulationThreadId = Environment.CurrentManagedThreadId;
    internal static bool OnSimulationThread => simulationThreadId != 0 && Environment.CurrentManagedThreadId == simulationThreadId;

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static int Capture(long[] output)
    {
        var stack = new StackTrace(2, false);
        int count = Math.Min(stack.FrameCount, output.Length);
        for (int i = 0; i < count; i++)
        {
            var method = stack.GetFrame(i)?.GetMethod();
            if (method == null) { output[i] = 0; continue; }
            if (!ids.TryGetValue(method, out long id))
            {
                if (names.Count >= MaxMethods) { output[i] = 0; continue; }
                id = names.Count;
                ids.Add(method, id);
                names.Add(method.FullDescription());
            }
            output[i] = id;
        }
        return count;
    }

    internal static string Resolve(long id) => id >= 0 && id < names.Count ? names[(int)id] : "<unavailable>";

    internal static void ReportFailure(Exception error)
    {
        if (warned) return;
        warned = true;
        Log.Warning($"Multiplayer: a managed desync stack could not be captured; RNG event tracking continues. {error}");
    }
}
