using System;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using HarmonyLib;
using Multiplayer.Client;
using Multiplayer.Common;
using Multiplayer.Common.Networking.Packet;

static class Program
{
    static int checks;
    static void Check(bool condition, string name) { if (!condition) throw new Exception(name); checks++; Console.WriteLine("PASS: " + name); }
    static void Patch(Harmony harmony, MethodBase method)
    {
        harmony.Patch(method, prefix: new HarmonyMethod(typeof(RenderProfiler), "Begin"), finalizer: new HarmonyMethod(typeof(RenderProfiler), "End"));
    }
    static void Main()
    {
        Console.WriteLine("Architecture=" + System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture);
        var type = typeof(RenderProfiler);
        var roots = ((ValueTuple<Type, string>[])AccessTools.Field(type, "roots").GetValue(null));
        foreach (var root in roots)
            Check(Array.Exists(root.Item1.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly), m => m.Name == root.Item2), "installed game stage exists: " + root.Item1.FullName + "." + root.Item2);
        var simulationRoots = ((ValueTuple<string, string>[])AccessTools.Field(type, "simulationRoots").GetValue(null));
        var stageHarmony = new Harmony("render-profile.simulation-stages.smoke");
        foreach (var root in simulationRoots)
        {
            var stageType = AccessTools.TypeByName(root.Item1);
            Check(stageType != null && Array.Exists(stageType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly), m => m.Name == root.Item2), "installed simulation stage exists: " + root.Item1 + "." + root.Item2);
            // Plant's graphics initialization needs Unity; verify its methods exist,
            // but leave actual hook installation for the in-game validation.
            if (root.Item1 != "RimWorld.Plant")
            {
                foreach (var method in stageType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(m => m.Name == root.Item2))
                {
                    Patch(stageHarmony, method);
                    Check(Harmony.GetPatchInfo(method)?.Owners.Contains(stageHarmony.Id) == true, "real simulation stage accepts timing hooks: " + method);
                }
            }
        }
        stageHarmony.UnpatchAll(stageHarmony.Id);
        var session = new RenderTimingSession(2);
        AccessTools.Field(type, "session").SetValue(null, session);
        AccessTools.Field(type, "mainThread").SetValue(null, Thread.CurrentThread.ManagedThreadId);
        var indices = (Dictionary<MethodBase, int>)AccessTools.Field(type, "indices").GetValue(null);
        var outer = AccessTools.Method(typeof(Program), nameof(Outer)); var inner = AccessTools.Method(typeof(Program), nameof(Inner));
        indices.Add(outer, 0); indices.Add(inner, 1);
        var h = new Harmony("render-profile.smoke"); Patch(h, outer); Patch(h, inner);
        Check(Outer(4, false) == 6 && session.Snapshot()[0].Calls == 0, "disabled instrumentation preserves return values and records nothing");
        session.Start();
        Check(Outer(4, false) == 6, "enabled instrumentation preserves return values");
        var stats = session.Snapshot();
        Check(stats[0].Calls == 1 && stats[1].Calls == 1, "actual Harmony prefix/finalizer records nested calls");
        Check(stats[0].Inclusive >= stats[1].Inclusive && stats[0].Exclusive + stats[1].Inclusive == stats[0].Inclusive, "nested elapsed and exclusive timing agree under game Mono");
        bool caught = false;
        try { Outer(4, true); } catch (InvalidOperationException e) { caught = e.Message == "original exception"; }
        Check(caught, "profiling finalizer preserves the game's original exception");
        Check(session.Snapshot()[0].Calls == 2 && session.Snapshot()[1].Calls == 2 && session.Dropped == 0, "throwing nested calls unwind timing scopes without leaks");
        Exception threadFailure = null;
        var worker = new Thread(() => { try { Outer(1, false); } catch (Exception e) { threadFailure = e; } });
        worker.Start(); worker.Join();
        Check(threadFailure == null && session.Snapshot()[0].Calls == 2, "worker-thread drawing is excluded safely from main-thread capture");
        session.Stop(); Outer(2, false);
        Check(session.Snapshot()[0].Calls == 2, "stopping recording prevents further measurements");
        var component = (AsyncTimeComp)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(AsyncTimeComp));
        var map = (Verse.Map)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Verse.Map));
        AccessTools.Field(typeof(Verse.Map), "uniqueID").SetValue(map, 44); component.map = map; component.mapTicks = 100;
        var captureType = type.GetNestedType("MapCapture", BindingFlags.NonPublic);
        var capture = Activator.CreateInstance(captureType, true);
        AccessTools.Field(captureType, "component").SetValue(capture, component);
        var captures = (System.Collections.IDictionary)AccessTools.Field(type, "mapCaptures").GetValue(null); captures.Add(44, capture);
        var mapTick = AccessTools.Method(typeof(AsyncTimeComp), nameof(AsyncTimeComp.Tick));
        h.Patch(mapTick, prefix: new HarmonyMethod(type, "BeginMap") { priority = Priority.First }, finalizer: new HarmonyMethod(type, "EndMap"));
        h.Patch(mapTick, prefix: new HarmonyMethod(typeof(Program), nameof(MapBody)) { priority = Priority.Last });
        session.Start(); component.Tick();
        var counter = (TickTimingCounter)AccessTools.Field(captureType, "timing").GetValue(capture);
        Check(counter.Calls == 1 && counter.AdvancedTicks == 1 && component.mapTicks == 101, "actual map tick hook measures advances without changing the controlled body");
        failMap = true; caught = false;
        try { component.Tick(); } catch (InvalidOperationException) { caught = true; }
        Check(caught && counter.Exceptions == 1 && counter.AdvancedTicks == 2, "map timing preserves exceptions and records partial advancement explicitly");
        session.Stop(); failMap = false; component.Tick();
        Check(counter.Calls == 2, "disabled map timing does not collect data");
        TestHealthAttribution(type, session);
        TestPauseLatency(type, session);
        captures.Clear();
        h.UnpatchAll(h.Id);
        TestFullInstall(type, indices);
        Console.WriteLine("Render profiler smoke: " + checks + " checks passed");
    }
    static bool failMap;
    static void TestHealthAttribution(Type profiler, RenderTimingSession session)
    {
        T Empty<T>() => (T)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(T));
        var hediff = Empty<Verse.Hediff>(); var def = Empty<Verse.HediffDef>(); def.defName = "FixtureHediff"; hediff.def = def;
        var groups = (System.Collections.IDictionary)AccessTools.Field(profiler, "healthTimings").GetValue(null); groups.Clear();
        var hooks = profiler.GetNestedType("HealthAttributionHooks", BindingFlags.NonPublic);
        var begin = AccessTools.Method(hooks, "BeginHealth"); var end = AccessTools.Method(hooks, "EndHealth");
        var target = AccessTools.DeclaredMethod(typeof(Verse.Hediff), "TickInterval", new[] { typeof(int) });
        session.Start();
        var arguments = new object[] { hediff, target, null }; begin.Invoke(null, arguments);
        var error = new InvalidOperationException("fixture exception");
        Check(ReferenceEquals(end.Invoke(null, new[] { error, arguments[2] }), error), "health attribution preserves original exceptions");
        Check(groups.Count == 1, "health attribution records the condition and method");
        var key = groups.Keys.Cast<object>().First();
        Check(key.ToString().Contains("FixtureHediff"), "health attribution identifies the hediff definition");
        for (int i = 0; i < 260; i++)
        {
            hediff.def = Empty<Verse.HediffDef>();
            arguments[2] = null; begin.Invoke(null, arguments); end.Invoke(null, new[] { null, arguments[2] });
        }
        Check(groups.Count == 256 && (long)AccessTools.Field(profiler, "otherHealthCalls").GetValue(null) > 0, "health attribution bounds its groups and accounts for overflow");
        groups.Clear();
        var hook = new Harmony("render-profile.health-attribution.smoke");
        // Regression: different __state types must coexist when hooks share a target.
        Patch(hook, target);
        hook.Patch(target, prefix: new HarmonyMethod(hooks, "BeginHealth") { priority = Priority.First }, finalizer: new HarmonyMethod(hooks, "EndHealth"));
        hook.Patch(target, prefix: new HarmonyMethod(typeof(Program), nameof(SkipHediffBody)) { priority = Priority.Last });
        hediff.TickInterval(1);
        Check(groups.Count == 1, "actual Harmony-wrapped hediff records attribution alongside the generic hook");
        hook.UnpatchAll(hook.Id);
        int capturedCount = groups.Count;
        session.Stop(); arguments[2] = null; begin.Invoke(null, arguments); end.Invoke(null, new[] { null, arguments[2] });
        Check(groups.Count == capturedCount, "disabled health attribution records nothing");
        groups.Clear();
        var bench = new Harmony("render-profile.health-overhead.smoke");
        bench.Patch(target, prefix: new HarmonyMethod(typeof(Program), nameof(SkipHediffBody)) { priority = Priority.Last });
        for (int i = 0; i < 1000; i++) hediff.TickInterval(1);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 200000; i++) hediff.TickInterval(1);
        watch.Stop(); long baseline = watch.ElapsedTicks;
        bench.Patch(target, prefix: new HarmonyMethod(hooks, "BeginHealth") { priority = Priority.First }, finalizer: new HarmonyMethod(hooks, "EndHealth"));
        for (int i = 0; i < 1000; i++) hediff.TickInterval(1);
        watch.Restart(); for (int i = 0; i < 200000; i++) hediff.TickInterval(1); watch.Stop();
        Console.WriteLine("BENCH: 200000 stubbed hediff calls: baseline " + baseline * 1000d / System.Diagnostics.Stopwatch.Frequency + " ms; profiler disabled " + watch.Elapsed.TotalMilliseconds + " ms (not an in-game benchmark)");
        bench.UnpatchAll(bench.Id);
    }
    static bool SkipHediffBody() => false;
    static void TestPauseLatency(Type profiler, RenderTimingSession session)
    {
        T Empty<T>() => (T)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(T));
        var oldGame = Multiplayer.Client.Multiplayer.game; var oldSession = Multiplayer.Client.Multiplayer.session;
        var game = Empty<MultiplayerGame>(); game.gameComp = new Multiplayer.Client.Comp.MultiplayerGameComp { timeControl = TimeControl.LowestWins };
        var network = Empty<MultiplayerSession>(); network.playerId = 7;
        Multiplayer.Client.Multiplayer.game = game; Multiplayer.Client.Multiplayer.session = network;
        var hooks = profiler.GetNestedType("PauseLatencyHooks", BindingFlags.NonPublic);
        var request = AccessTools.Method(hooks, "Request"); var applied = AccessTools.Method(hooks, "Applied");
        AccessTools.Field(profiler, "pauseRequestAt").SetValue(null, 0L); AccessTools.Field(profiler, "pauseApplied").SetValue(null, 0);
        session.Start(); request.Invoke(null, new object[] { TimeVote.Paused });
        Check((long)AccessTools.Field(profiler, "pauseRequestAt").GetValue(null) != 0, "local pause request starts response timing");
        var other = new ScheduledCommand(CommandType.TimeSpeedVote, 0, 0, 0, 8, new byte[5]);
        applied.Invoke(null, new object[] { other });
        Check((int)AccessTools.Field(profiler, "pauseApplied").GetValue(null) == 0, "other players' pause votes do not complete the sample");
        var own = new ScheduledCommand(CommandType.TimeSpeedVote, 0, 0, 0, 7, new byte[5]);
        applied.Invoke(null, new object[] { own });
        Check((int)AccessTools.Field(profiler, "pauseApplied").GetValue(null) == 1 && (long)AccessTools.Field(profiler, "pauseRequestAt").GetValue(null) == 0, "local pause command completes the response sample");
        session.Stop(); request.Invoke(null, new object[] { TimeVote.Paused });
        Check((long)AccessTools.Field(profiler, "pauseRequestAt").GetValue(null) == 0, "disabled pause timing records nothing");
        var connection = new PauseAckConnection(); AccessTools.PropertySetter(typeof(ConnectionBase), "State").Invoke(connection, new object[] { ConnectionStateEnum.ClientPlaying }); network.client = connection;
        own.pauseBarrierId = 42; LocalPauseFeedback.Applied(own);
        Check(connection.last == Packets.Client_PauseBarrier, "an applied pause sends its barrier acknowledgement");
        var response = BinderOf.Identity<ClientPauseBarrierPacket>().Deserialize(connection.payload);
        Check(response.id == 42 && !response.release, "the acknowledgement carries the scheduled barrier identifier");
        connection.last = 0; own.pauseBarrierId = 0; LocalPauseFeedback.Applied(own);
        Check(connection.last == 0, "commands without a live barrier send no acknowledgement");
        Multiplayer.Client.Multiplayer.game = oldGame; Multiplayer.Client.Multiplayer.session = oldSession;
    }
    static bool SkipLog(string text) { Console.WriteLine("fixture game log: " + text); return false; }
    static void TestFullInstall(Type profiler, Dictionary<MethodBase, int> indices)
    {
        AccessTools.Field(profiler, "session").SetValue(null, null);
        indices.Clear();
        ((System.Collections.IList)AccessTools.Field(profiler, "names").GetValue(null)).Clear();
        ((System.Collections.IList)AccessTools.Field(profiler, "coverage").GetValue(null)).Clear();
        var logHook = new Harmony("render-profile.full-install-log.smoke");
        foreach (var name in new[] { "Message", "Warning" })
            logHook.Patch(AccessTools.Method(typeof(Verse.Log), name, new[] { typeof(string) }), prefix: new HarmonyMethod(typeof(Program), nameof(SkipLog)));
        RenderProfiler.Install();
        Check(AccessTools.Field(profiler, "session").GetValue(null) != null, "complete health profiler installation succeeds");
        var healthMethod = AccessTools.DeclaredMethod(typeof(Verse.Hediff), "TickInterval", new[] { typeof(int) });
        Check(Harmony.GetPatchInfo(healthMethod)?.Prefixes.Any(p => p.PatchMethod.Name == "BeginHealth") == true, "complete installation registers the hediff attribution hook");
        var pathMethod = AccessTools.DeclaredMethod(typeof(Verse.AI.Pawn_PathFollower), "PatherTick");
        Check(Harmony.GetPatchInfo(pathMethod)?.Owners.Contains("rwmt.Multiplayer.render-profile") == true, "complete installation registers the top-level path follower timer");
        var gui = AccessTools.Method(typeof(RimWorld.UIRoot_Play), "UIRootOnGUI");
        Check(Harmony.GetPatchInfo(gui)?.Prefixes.Any(p => p.PatchMethod.Name == "OnGui") == true, "complete installation registers the recording hotkey");
        var sendVote = AccessTools.DeclaredMethod(typeof(Multiplayer.Client.AsyncTime.TimeControlPatch), "SendTimeVote", new[] { typeof(TimeVote) });
        var applyVote = AccessTools.DeclaredMethod(typeof(Multiplayer.Client.AsyncTime.AsyncWorldTimeComp), "HandleTimeVote");
        Check(Harmony.GetPatchInfo(sendVote)?.Prefixes.Any(p => p.PatchMethod.Name == "Request") == true && Harmony.GetPatchInfo(applyVote)?.Postfixes.Any(p => p.PatchMethod.Name == "Applied") == true, "complete installation registers both pause-latency hooks");
        new Harmony("rwmt.Multiplayer.render-profile").UnpatchAll("rwmt.Multiplayer.render-profile");
        logHook.UnpatchAll(logHook.Id);
        AccessTools.Field(profiler, "session").SetValue(null, null);
    }
    static bool MapBody(AsyncTimeComp __instance) { __instance.mapTicks++; if (failMap) throw new InvalidOperationException("map fixture"); return false; }
    sealed class PauseAckConnection : ConnectionBase
    {
        public Packets last; public byte[] payload;
        protected override void SendRaw(byte[] raw, bool reliable) { last = (Packets)(raw[0] & 0x3f); payload = raw.Skip(1).ToArray(); }
        protected override void OnClose(ServerDisconnectPacket? goodbye) { }
    }
    [MethodImpl(MethodImplOptions.NoInlining)] static int Outer(int input, bool fail) => Inner(input, fail) + 1;
    [MethodImpl(MethodImplOptions.NoInlining)] static int Inner(int input, bool fail)
    {
        if (fail) throw new InvalidOperationException("original exception");
        Thread.SpinWait(10000); return input + 1;
    }
}
