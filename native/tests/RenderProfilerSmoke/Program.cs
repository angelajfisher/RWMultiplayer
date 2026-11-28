using System;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using HarmonyLib;
using Multiplayer.Client;
using Multiplayer.Common;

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
                var method = AccessTools.DeclaredMethod(stageType, root.Item2);
                Patch(stageHarmony, method);
                Check(Harmony.GetPatchInfo(method)?.Owners.Contains(stageHarmony.Id) == true, "real simulation stage accepts timing hooks: " + root.Item1 + "." + root.Item2);
            }
        }
        foreach (string pathTypeName in (string[])AccessTools.Field(type, "completePathTypes").GetValue(null))
        {
            var pathType = AccessTools.TypeByName(pathTypeName);
            Check(pathType != null, "complete path profiling type exists: " + pathTypeName);
            foreach (var method in pathType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (method.IsAbstract || method.ContainsGenericParameters || method.GetMethodBody() == null) continue;
                Patch(stageHarmony, method);
                Check(Harmony.GetPatchInfo(method)?.Owners.Contains(stageHarmony.Id) == true, "path method accepts timing hooks: " + method);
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
        TestJobAttribution(type, session);
        captures.Clear();
        h.UnpatchAll(h.Id);
        TestFullInstall(type, indices);
        Console.WriteLine("Render profiler smoke: " + checks + " checks passed");
    }
    static bool failMap;
    static void TestJobAttribution(Type profiler, RenderTimingSession session)
    {
        T Empty<T>() => (T)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(T));
        var driver = Empty<Verse.AI.JobDriver_Wait>();
        var job = Empty<Verse.AI.Job>(); var def = Empty<Verse.JobDef>(); def.defName = "FixtureJob"; job.def = def; driver.job = job;
        var toil = Empty<Verse.AI.Toil>(); toil.tickIntervalAction = FixtureAction;
        AccessTools.Field(typeof(Verse.AI.JobDriver), "toils").SetValue(driver, new List<Verse.AI.Toil> { toil });
        AccessTools.Field(typeof(Verse.AI.JobDriver), "curToilIndex").SetValue(driver, 0);
        var groups = (System.Collections.IDictionary)AccessTools.Field(profiler, "jobTimings").GetValue(null);
        groups.Clear();
        var jobHooks = profiler.GetNestedType("JobAttributionHooks", BindingFlags.NonPublic);
        var begin = AccessTools.Method(jobHooks, "BeginJob"); var end = AccessTools.Method(jobHooks, "EndJob");
        session.Start();
        var arguments = new object[] { driver, null }; begin.Invoke(null, arguments);
        var error = new InvalidOperationException("fixture exception");
        Check(ReferenceEquals(end.Invoke(null, new[] { error, arguments[1] }), error), "job attribution preserves original exceptions");
        Check(groups.Count == 1, "job attribution records the job and current action");
        var key = groups.Keys.Cast<object>().First();
        Check(key.ToString().Contains("FixtureAction"), "job attribution identifies the current interval action");
        for (int i = 0; i < 260; i++)
        {
            job.def = Empty<Verse.JobDef>();
            arguments[1] = null; begin.Invoke(null, arguments); end.Invoke(null, new[] { null, arguments[1] });
        }
        Check(groups.Count == 256 && (long)AccessTools.Field(profiler, "otherJobCalls").GetValue(null) > 0, "job attribution bounds its groups and accounts for overflow");
        groups.Clear();
        var jobHook = new Harmony("render-profile.job-attribution.smoke");
        var jobMethod = AccessTools.DeclaredMethod(typeof(Verse.AI.JobDriver), "DriverTickInterval");
        Patch(jobHook, jobMethod);
        jobHook.Patch(jobMethod, prefix: new HarmonyMethod(jobHooks, "BeginJob") { priority = Priority.First }, finalizer: new HarmonyMethod(jobHooks, "EndJob"));
        jobHook.Patch(jobMethod, prefix: new HarmonyMethod(typeof(Program), nameof(SkipDriverBody)) { priority = Priority.Last });
        driver.DriverTickInterval(1);
        Check(groups.Count == 1, "actual Harmony-wrapped job interval records attribution");
        jobHook.UnpatchAll(jobHook.Id);
        int capturedCount = groups.Count;
        session.Stop(); arguments[1] = null; begin.Invoke(null, arguments); end.Invoke(null, new[] { null, arguments[1] });
        Check(groups.Count == capturedCount, "disabled job attribution records nothing");
        groups.Clear();
    }
    static void FixtureAction(int delta) { }
    static bool SkipDriverBody() => false;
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
        Check(AccessTools.Field(profiler, "session").GetValue(null) != null, "complete profiler installation succeeds with both job hooks present");
        var jobMethod = AccessTools.DeclaredMethod(typeof(Verse.AI.JobDriver), "DriverTickInterval");
        var patches = Harmony.GetPatchInfo(jobMethod);
        Check(patches?.Prefixes.Any(p => p.PatchMethod.Name == "Begin") == true && patches.Prefixes.Any(p => p.PatchMethod.Name == "BeginJob"), "complete installation keeps both independent job prefixes");
        var gui = AccessTools.Method(typeof(RimWorld.UIRoot_Play), "UIRootOnGUI");
        Check(Harmony.GetPatchInfo(gui)?.Prefixes.Any(p => p.PatchMethod.Name == "OnGui") == true, "complete installation registers the recording hotkey");
        new Harmony("rwmt.Multiplayer.render-profile").UnpatchAll("rwmt.Multiplayer.render-profile");
        logHook.UnpatchAll(logHook.Id);
        AccessTools.Field(profiler, "session").SetValue(null, null);
    }
    static bool MapBody(AsyncTimeComp __instance) { __instance.mapTicks++; if (failMap) throw new InvalidOperationException("map fixture"); return false; }
    [MethodImpl(MethodImplOptions.NoInlining)] static int Outer(int input, bool fail) => Inner(input, fail) + 1;
    [MethodImpl(MethodImplOptions.NoInlining)] static int Inner(int input, bool fail)
    {
        if (fail) throw new InvalidOperationException("original exception");
        Thread.SpinWait(10000); return input + 1;
    }
}
