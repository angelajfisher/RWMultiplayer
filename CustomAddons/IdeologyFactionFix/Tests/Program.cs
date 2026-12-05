using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;
using IdeologyFactionFix;
using Multiplayer.Client;
using Multiplayer.Client.Comp;
using Multiplayer.Client.AsyncTime;
using Multiplayer.Common;
using Multiplayer.Common.Networking.Packet;
using RimWorld;
using RimWorld.Planet;
using Verse;
using MP = Multiplayer.Client.Multiplayer;

static class Program
{
    static int checks;
    static bool failAssign;
    static int pawnListReads;
    static bool renderInterface;
    static Pawn[] removedHolders;
    static readonly List<Pawn> pawns = new();
    static T Empty<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));
    static void Set(object o, string field, object value) => AccessTools.Field(o.GetType(), field).SetValue(o, value);
    static void Check(bool condition, string text) { if (!condition) throw new Exception(text); checks++; Console.WriteLine("PASS: " + text); }
    static Faction Faction(int id)
    {
        var f = Empty<Faction>(); f.def = new FactionDef { isPlayer = true }; Set(f,"loadID",id); f.ideos = new FactionIdeosTracker(f); return f;
    }
    static Pawn Pawn(Faction f, Ideo ideo, int id)
    {
        var p = Empty<Pawn>(); p.def = Empty<ThingDef>(); p.def.race = new RaceProperties { intelligence = Intelligence.Humanlike }; p.thingIDNumber = id; Set(p,"mapIndexOrState",(sbyte)-1); Set(p,"factionInt",f);
        p.ideo = new Pawn_IdeoTracker(p); Set(p.ideo,"ideo",ideo); p.guest = Empty<Pawn_GuestTracker>(); Set(p.guest,"pawn",p); pawns.Add(p); return p;
    }
    static Map Map(Faction f, int id)
    {
        var parent = Empty<Settlement>(); Set(parent,"factionInt",f); parent.def = new WorldObjectDef { canBePlayerHome = true };
        var map = Empty<Map>(); Set(map,"uniqueID",id); map.info = new MapInfo { parent = parent }; map.treeDestructionTracker = new TreeDestructionTracker(map);
        Set(map,"components",new List<MapComponent> { new IdeologyTreeData(map) }); return map;
    }
    static void Main(string[] args)
    {
        var a = Faction(20); var b = Faction(22); var spectator = Faction(21);
        var game = Empty<Game>(); var world = Empty<World>(); var fm = Empty<FactionManager>();
        Set(fm,"ofPlayer",a); Set(fm,"allFactions",new List<Faction> { spectator, a, b }); Set(world,"factionManager",fm);
        Set(game,"questManager",new QuestManager()); Set(game,"worldInt",world); Set(game,"maps",new List<Map>()); Set(game,"tickManager",Empty<TickManager>());
        var data = new IdeologyColonyData(game); Set(game,"components",new List<GameComponent> { data }); Current.Game = game;
        MP.game = Empty<MultiplayerGame>(); MP.game.worldComp = Empty<MultiplayerWorldComp>(); MP.game.worldComp.spectatorFaction = spectator;
        MP.game.gameComp = new MultiplayerGameComp { multifaction = true }; MP.session = Empty<MultiplayerSession>(); MP.session.client = new DummyConnection();
        var h = new Harmony("ideology.smoke");
        h.Patch(AccessTools.Method(typeof(DefOfHelper),nameof(DefOfHelper.EnsureInitializedInCtor)),prefix:new HarmonyMethod(typeof(Program),nameof(Skip)));
        HistoryEventDefOf.CutTree=new HistoryEventDef { defName="CutTree" };
        HistoryEventDefOf.MinifiedTreeDied=new HistoryEventDef { defName="MinifiedTreeDied" };
        h.Patch(AccessTools.PropertyGetter(typeof(PawnsFinder),nameof(PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive)),prefix:new HarmonyMethod(typeof(Program),nameof(PawnList)));
        h.Patch(AccessTools.Method(typeof(Precept_Role),"Notify_PawnAssigned"),prefix:new HarmonyMethod(typeof(Program),nameof(Skip)));
        h.Patch(AccessTools.Method(typeof(Precept_Role),"Notify_PawnUnassigned"),prefix:new HarmonyMethod(typeof(Program),nameof(Skip)));
        h.Patch(AccessTools.Method(typeof(Precept_Role),"ValidatePawn"),prefix:new HarmonyMethod(typeof(Program),nameof(Valid)));
        foreach (string name in new[] { "Error", "Warning", "Message" }) h.Patch(AccessTools.Method(typeof(Log),name,new[]{typeof(string)}),prefix:new HarmonyMethod(typeof(Program),nameof(Print)));
        h.Patch(AccessTools.Method(typeof(GenTypes),nameof(GenTypes.GetTypeInAnyAssembly)),prefix:new HarmonyMethod(typeof(Program),nameof(FixtureType)));
        IdeologyFactionFixMod.ApplyPatches();
        h.Patch(AccessTools.Method(typeof(Precept_RoleSingle),nameof(Precept_RoleSingle.Assign)),prefix:new HarmonyMethod(typeof(Program),nameof(MaybeThrow)){priority=Priority.Last});
        var ideo = new Ideo { id=12 }; a.ideos.IdeosMinorListForReading.Add(ideo); b.ideos.IdeosMinorListForReading.Add(ideo); var p1=Pawn(a,ideo,101); var p2=Pawn(a,ideo,102); var p3=Pawn(b,ideo,103);
        TestFollowerRefreshCadence(game);
        TestFollowerCountFreshness(a,b,ideo,p1);
        TestRenderFollowerCounts(a,b,ideo,p1);
        BenchmarkFollowerCounts(a,b,ideo);
        TestRoleStateCountShortcuts(a,ideo,p1);
        Check(ideo.ColonistBelieverCountCached==2,"follower count excludes another colony's believer");
        Set(fm,"ofPlayer",b); Check(ideo.ColonistBelieverCountCached==1,"the same ideology has a distinct count for the other faction");
        Check(!ideo.ObligationsActive,"one believer does not activate minor-ideology obligations");
        var role = new Precept_RoleSingle { ideo=ideo,def=new PreceptDef { activationBelieverCount=3,deactivationBelieverCount=0 },chosenPawn=null };
        Set(role,"ID",123); role.chosenPawn = new IdeoRoleInstance(role); Set(ideo,"precepts",new List<Precept> { role }); ideo.cachedPossibleRoles.Add(role);
        role.RecacheActivity();
        Check(!Active(role),"pooled 2+1 believers cannot activate a role for the smaller colony");
        Set(fm,"ofPlayer",a); Check(!Active(role),"pooled 2+1 believers cannot activate a role for the larger colony");
        Pawn(a,ideo,104); role.RecacheActivity(); Check(Active(role),"three local believers activate their own role");
        Set(fm,"ofPlayer",b); Check(!Active(role),"another colony remains below its own activation threshold");
        Pawn(b,ideo,105); Pawn(b,ideo,106); role.RecacheActivity(); Check(Active(role),"second colony independently activates at three believers");
        role.Assign(p3,false); Set(fm,"ofPlayer",a); role.Assign(p1,false);
        Check(role.ChosenPawnSingle()==p1 && role.IsAssigned(p1),"first colony keeps its appointed role holder");
        Set(fm,"ofPlayer",b); Check(role.ChosenPawnSingle()==p3 && role.IsAssigned(p3),"appointing in another colony does not displace this holder");
        Check(role.IsAssigned(p1),"pawn-facing assigned check resolves the pawn's faction rather than the viewer");
        var seq=role.ChosenPawns(); Set(fm,"ofPlayer",a); Check(seq.Single()==p3,"chosen-pawn iterator captures the scoped holder before the outer state is restored");
        var sa=data.Read(role,a); var sb=data.Read(role,b); sa.instance.abilities=new List<Ability>(); sb.instance.abilities=new List<Ability>();
        Check(!ReferenceEquals(role.AbilitiesFor(p1),role.AbilitiesFor(p3)),"role abilities are stored separately for each faction");
        var ability = Empty<Ability>(); ability.def = Empty<AbilityDef>(); ability.def.defName="FixturePreachHealth"; sb.instance.abilities.Add(ability);
        var tracker = new Pawn_AbilityTracker(p3); p3.abilities = tracker;
        h.Patch(AccessTools.PropertyGetter(typeof(ModsConfig),nameof(ModsConfig.IdeologyActive)),prefix:new HarmonyMethod(typeof(Program),nameof(Valid)));
        h.Patch(AccessTools.PropertyGetter(typeof(ModsConfig),nameof(ModsConfig.AnomalyActive)),prefix:new HarmonyMethod(typeof(Program),nameof(Disabled)));
        sb.active=true; sa.active=false; Set(fm,"ofPlayer",a);
        var actual = (List<Ability>)AccessTools.PropertyGetter(typeof(Pawn_AbilityTracker),nameof(Pawn_AbilityTracker.AllAbilitiesForReading)).Invoke(tracker,null);
        Check(actual.Contains(ability),"pawn ability list includes its own faction's active role while another faction is current");
        Check(RimWorld.Faction.OfPlayer==a && FactionContext.stack.Count==0,"ability tracker restores the prior faction context");
        sa.active=true;
        TestRoleLoadGuard(role,ideo,a,b,p1,p3,data,fm);
        TestRoleTickCadence(role,a,b,data);
        var unrelated=new Ideo { id=13 }; var foreignRole=new Precept_RoleSingle { ideo=unrelated,def=new PreceptDef() }; unrelated.cachedPossibleRoles.Add(foreignRole);
        var ritual=Empty<Precept_Ritual>(); ritual.ideo=ideo;
        var selector=AccessTools.Method(typeof(IdeologyFactionFixMod).Assembly.GetType("IdeologyFactionFix.RitualRoleSelection"),"ForRitual");
        var choices=(List<Precept_Role>)selector.Invoke(null,new object[]{ritual,a});
        Check(choices.Contains(role) && !choices.Contains(foreignRole),"ritual role selector uses current ritual ideology rather than stale unrelated roles");
        int count=data.roles.Count; var unused=Faction(33); using(RoleScope.Enter(role,unused,false)) { _=role.ChosenPawnSingle(); }
        Check(data.roles.Count==count,"read-only UI scope does not add persistent save state");
        int depth=FactionContext.stack.Count; var original=role.chosenPawn;
        try { using(RoleScope.Enter(role,b,false)) throw new InvalidOperationException(); } catch(InvalidOperationException) { }
        Check(RimWorld.Faction.OfPlayer==a && FactionContext.stack.Count==depth && role.chosenPawn==original,"exceptions restore the original role fields and faction context");
        failAssign=true; bool caught=false;
        try { role.Assign(p3,false); } catch(InvalidOperationException e) { caught=e.Message=="fixture assignment failure"; } finally { failAssign=false; }
        Check(caught && RimWorld.Faction.OfPlayer==a && FactionContext.stack.Count==depth,"actual Harmony assignment finalizer preserves exceptions and restores faction context");
        role.Unassign(p1,false); Set(fm,"ofPlayer",b); Check(role.ChosenPawnSingle()==p3,"unassigning one colony's pawn leaves the other colony's holder intact");
        var ma=Map(a,1); var mb=Map(b,6); var ta=ma.GetComponent<IdeologyTreeData>(); var tb=mb.GetComponent<IdeologyTreeData>();
        Set(ma.treeDestructionTracker,"playerTreeDestructionTicks",new List<int>{10,20});
        ta.Migrate(); tb.Migrate(); Check(ta.Count(a,100)==2 && ta.Count(b,100)==0,"legacy tree damage stays with its original map and owner");
        Check(tb.Count(b,100)==0,"legacy tree history is not copied to another colony's map");
        ta.Record(b,100); Check(ta.Count(a,100)==2,"a visitor's tree damage does not increment the owning colony's responsibility counter");
        tb.Record(b,100); Check(tb.Count(b,100)==1 && ta.Count(a,100)==2,"new tree damage remains map- and faction-local");
        Check(ta.Count(a,900021)==0,"tree damage expires after the vanilla fifteen-day window");
        Set(fm,"ofPlayer",a); role.Assign(p1,false);
        var multi=new Precept_RoleMulti(); multi.chosenPawns.Add(new IdeoRoleInstance(multi){pawn=p1}); multi.chosenPawns.Add(new IdeoRoleInstance(multi){pawn=p3});
        Check(multi.ChosenPawns().SequenceEqual(new[]{p1}),"multi-holder role capacity and vacancy queries enumerate only the local faction");
        Set(fm,"ofPlayer",b); Check(multi.ChosenPawns().SequenceEqual(new[]{p3}),"multi-holder roles keep another faction's roster separate"); Set(fm,"ofPlayer",a);
        TestTreeHooks(a,b,p1,p3,ma,mb,game);
        TestSave(data,role,a,b,args[0]);
        Benchmark(role,p1);
        h.Patch(AccessTools.Method(typeof(Ideo),nameof(Ideo.RemovePrecept)),prefix:new HarmonyMethod(typeof(Program),nameof(RemoveRoleBody)){priority=Priority.Last});
        ideo.RemovePrecept(role);
        Check(removedHolders.Length==2 && removedHolders.Contains(p1) && removedHolders.Contains(p3),"shared definition removal enumerates and cleans up every colony's role holder");
        Check(data.roles.Count==0,"removed roles leave no unresolved references in the next save");
        MP.game.gameComp.multifaction=false; Set(ideo,"colonistBelieverCountCached",42); Check(ideo.ColonistBelieverCountCached==42,"single-faction gameplay retains the vanilla cached-count path");
        Console.WriteLine("Ideology faction smoke: "+checks+" checks passed");
    }
    static void TestSave(IdeologyColonyData data,Precept_RoleSingle role,Faction a,Faction b,string folder)
    {
        string path=Path.Combine(folder,"ideology-faction-save.xml");
        Scribe.saver.InitSaving(path,"ideology");
        data.ExposeData();
        var checker=AccessTools.Field(typeof(ScribeSaver),"loadIDsErrorsChecker").GetValue(Scribe.saver);
        foreach(var obj in new object[]{role,a,b,data.Read(role,a).instance.pawn,data.Read(role,b).instance.pawn})
            AccessTools.Method(checker.GetType(),"RegisterDeepSaved").Invoke(checker,new[]{obj,"fixture-world"});
        Scribe.saver.FinalizeSaving();
        var text=File.ReadAllText(path);
        Check(text.Contains("Faction_20") && text.Contains("Faction_22") && text.Contains("Thing_"),"save data includes both faction references and surviving holder references");
        Check(text.IndexOf("Faction_20",StringComparison.Ordinal)<text.IndexOf("Faction_22",StringComparison.Ordinal),"faction role state serializes in deterministic faction order");
        var loaded=new IdeologyColonyData(Current.Game);
        Scribe.loader.InitLoading(path); loaded.ExposeData();
        Scribe.loader.crossRefs.RegisterForCrossRefResolve(loaded);
        Scribe.loader.initer.RegisterForPostLoadInit(loaded);
        var directory=AccessTools.Field(typeof(CrossRefHandler),"loadedObjectDirectory").GetValue(Scribe.loader.crossRefs);
        foreach(var obj in new ILoadReferenceable[]{role,a,b,data.Read(role,a).instance.pawn,data.Read(role,b).instance.pawn})
            AccessTools.Method(directory.GetType(),"RegisterLoaded").Invoke(directory,new object[]{obj});
        Scribe.loader.crossRefs.ResolveAllCrossReferences();
        Check(loaded.roles.All(s => s.instance.sourceRole==role),"role sources resolve before ability post-load initialization, independent of post-load order");
        Scribe.loader.initer.DoAllPostLoadInits();
        Scribe.loader.ForceStop();
        Check(loaded.roles.Count==2 && loaded.Read(role,a).instance.pawn==data.Read(role,a).instance.pawn && loaded.Read(role,b).instance.pawn==data.Read(role,b).instance.pawn,"both role holders survive real Scribe cross-reference resolution and post-load initialization");
        Check(loaded.Read(role,a).instance.sourceRole==role && loaded.Read(role,b).instance.sourceRole==role,"loaded role instances retain their original synchronized precept identity");
    }
    static void TestRoleLoadGuard(Precept_RoleSingle role, Ideo ideo, Faction a, Faction b, Pawn pa, Pawn pb, IdeologyColonyData data, FactionManager fm)
    {
        var saved = new List<Pawn>(pawns);
        var stateA = data.Read(role,a); var stateB = data.Read(role,b);
        role.def.deactivationBelieverCount = 1;
        pawns.RemoveAll(p => !ReferenceEquals(p,pa) && !ReferenceEquals(p,pb));
        foreach (var mode in new[] { LoadSaveMode.LoadingVars, LoadSaveMode.ResolvingCrossRefs, LoadSaveMode.PostLoadInit })
        {
            Scribe.mode=mode;
            role.RecacheActivity();
            Check(stateA.active && stateB.active && ReferenceEquals(stateA.instance.pawn,pa) && ReferenceEquals(stateB.instance.pawn,pb), "partial follower count cannot remove either faction's role while "+mode);
        }
        Scribe.mode=LoadSaveMode.Inactive; MP.reloading=true;
        role.RecacheActivity();
        Check(stateA.active && stateB.active && ReferenceEquals(stateA.instance.pawn,pa),"multiplayer snapshot reload preserves active roles and holders");
        MP.reloading=false; RoleLoadGuard.Begin();
        try { role.RecacheActivity(); Check(stateB.active && ReferenceEquals(stateB.instance.pawn,pb),"full game-load lifecycle blocks premature refresh even outside Scribe phases"); }
        finally { RoleLoadGuard.End(); }
        // Remove the ideology from the tracker to avoid UI-only letters in the headless fixture.
        a.ideos.IdeosMinorListForReading.Remove(ideo); b.ideos.IdeosMinorListForReading.Remove(ideo);
        role.RecacheActivity();
        Check(!stateA.active && !stateB.active && stateA.instance.pawn==null && stateB.instance.pawn==null,"a genuinely low follower count still deactivates roles after loading");
        a.ideos.IdeosMinorListForReading.Add(ideo); b.ideos.IdeosMinorListForReading.Add(ideo);
        pawns.Clear(); pawns.AddRange(saved); role.def.deactivationBelieverCount=0;
        stateA.active=true; stateB.active=true; stateA.instance.pawn=pa; stateB.instance.pawn=pb;
        Set(fm,"ofPlayer",a);
    }
    static void TestTreeHooks(Faction a,Faction b,Pawn pa,Pawn pb,Map ma,Map mb,Game game)
    {
        var cutMap=Map(a,8); var manager=Find.FactionManager; Set(manager,"ofPlayer",b);
        cutMap.treeDestructionTracker.Notify_TreeCut(pa);
        Check(cutMap.GetComponent<IdeologyTreeData>().Count(a,100)==1,"real cut notification attributes responsibility to the actor rather than the viewer");
        Check(cutMap.treeDestructionTracker.PlayerResponsibleTreeDestructionCount==0,"tree-counter getter does not expose another colony's history");
        Set(manager,"ofPlayer",a); Check(cutMap.treeDestructionTracker.PlayerResponsibleTreeDestructionCount==1,"tree-counter getter exposes this faction's own map history");
        game.Maps.Add(ma); game.Maps.Add(mb); Set(pa,"mapIndexOrState",(sbyte)0);
        var worker=new ThoughtWorker_Precept_TreeDensity();
        var stage=AccessTools.Method(typeof(ThoughtWorker_Precept_TreeDensity),"ThoughtStageIndex");
        Check((int)stage.Invoke(worker,new object[]{pa})==1,"tree-density thought reads the pawn's own map and faction counter");
        Set(pa,"mapIndexOrState",(sbyte)1);
        Check((int)stage.Invoke(worker,new object[]{pa})==0,"visiting another player's map does not inherit its tree-damage mood stage");
        Set(pa,"mapIndexOrState",(sbyte)-1);
        var memory=new PreceptComp_KnowsMemoryThought { thought=new ThoughtDef { thoughtClass=typeof(Thought_Memory) } };
        var patch=AccessTools.Method(typeof(IdeologyFactionFixMod).Assembly.GetType("IdeologyFactionFix.ScopeTreeMemories"),"Prefix");
        var cut=new HistoryEvent(HistoryEventDefOf.CutTree,pb.Named(HistoryEventArgsNames.Doer));
        Check(!(bool)patch.Invoke(null,new object[]{memory,cut,pa}),"foreign tree cutting is rejected for colony mood memories");
        memory.thought.thoughtClass=typeof(Thought_MemorySocial);
        Check((bool)patch.Invoke(null,new object[]{memory,cut,pa}),"actually witnessed social opinions retain the vanilla path");
    }
    static void Benchmark(Precept_RoleSingle role,Pawn pawn)
    {
        for(int i=0;i<2000;i++) { role.IsAssigned(pawn); role.ChosenPawns(); }
        var measure=typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread");
        var allocated=measure==null?null:(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),measure);
        long calibration=allocated?.Invoke()??0; var probe=new byte[1024]; GC.KeepAlive(probe);
        bool counterWorks=allocated!=null && allocated()>calibration;
        long before=allocated?.Invoke()??0; int collections=GC.CollectionCount(0);
        var timer=System.Diagnostics.Stopwatch.StartNew();
        for(int i=0;i<100000;i++) { if(!role.IsAssigned(pawn))throw new Exception("lost role"); role.ChosenPawns(); }
        timer.Stop();
        long bytes=(allocated?.Invoke()??0)-before;
        Console.WriteLine("BENCH 100000 assigned+roster pairs: "+timer.ElapsedMilliseconds+" ms; allocated="+(counterWorks?bytes.ToString():"counter unavailable")+"; gen0="+(GC.CollectionCount(0)-collections));
        Check(GC.CollectionCount(0)==collections && (!counterWorks || bytes<4096),"warm role reads require no gen0 collection (byte counter checked when supported)");
    }
    static bool Active(Precept_Role role) => (bool)AccessTools.PropertyGetter(typeof(Precept_Role),nameof(Precept_Role.Active)).Invoke(role,null);
    static void TestFollowerRefreshCadence(Game game)
    {
        var ideology = new Ideo { id = 33 };
        Set(ideology, "colonistBelieverCountCached", -1);
        RoleLoadGuard.Begin();
        try { ideology.RecacheColonistBelieverCount(); Check((int)AccessTools.Field(typeof(Ideo),"colonistBelieverCountCached").GetValue(ideology) == -1, "loading leaves the first full role refresh pending"); }
        finally { RoleLoadGuard.End(); }
        int before = pawnListReads;
        for (int tick = 0; tick < 120; tick++) { Set(Find.TickManager,"ticksGameInt",tick); ideology.IdeoTick(); }
        int reads = pawnListReads - before;
        Check(reads >= 2 && reads <= 4, "follower refresh runs initially and periodically instead of every world tick (reads=" + reads + ")");
        Check((int)AccessTools.Field(typeof(Ideo),"colonistBelieverCountCached").GetValue(ideology) == 0, "refresh clears vanilla's uninitialized marker with a faction-independent value");
        before = pawnListReads; ideology.RecacheColonistBelieverCount();
        Check(pawnListReads == before + 1, "explicit follower refresh requests still execute immediately");
        Set(Find.TickManager,"ticksGameInt",0);
    }
    static void TestRoleTickCadence(Precept_RoleSingle role, Faction a, Faction b, IdeologyColonyData data)
    {
        var original = PatchProcessor.GetOriginalInstructions(AccessTools.DeclaredMethod(typeof(Precept_Role),nameof(Precept_Role.Tick)));
        var rewritten = RoleTickOptimization.Transpile(original).ToList();
        Check(rewritten.Count(i => i.Calls(AccessTools.Method(typeof(RoleTickOptimization),nameof(RoleTickOptimization.Refresh)))) == 1 && rewritten.Any(i => i.Calls(AccessTools.DeclaredMethod(typeof(Precept),nameof(Precept.Tick)))), "role tick rewrite changes only the refresh call and keeps the base tick");
        bool rejected = false;
        try { RoleTickOptimization.Transpile(Array.Empty<CodeInstruction>()).ToList(); } catch (InvalidOperationException) { rejected = true; }
        Check(rejected,"a changed role tick fails closed instead of silently changing unrelated behavior");
        int before = pawnListReads;
        AsyncWorldTimeComp.tickingWorld = true;
        try
        {
            for (int tick=0;tick<120;tick++) { Set(Find.TickManager,"ticksGameInt",tick); role.Tick(); }
            int reads = pawnListReads-before;
            Check(reads > 0 && reads <= 8, "automatic world role refreshes are staggered rather than running every tick (reads="+reads+")");
            Check(data.Read(role,a).instance.pawn != null && data.Read(role,b).instance.pawn != null, "staggered role refresh preserves each faction's holder");
            before=pawnListReads; role.RecacheActivity();
            Check(pawnListReads>before,"an explicit role refresh still executes immediately during a world tick");
        }
        finally { AsyncWorldTimeComp.tickingWorld=false; Set(Find.TickManager,"ticksGameInt",0); }
        before=pawnListReads; role.Tick();
        Check(pawnListReads>before,"role ticks outside multiplayer world simulation retain their original refresh");
    }
    static void TestFollowerCountFreshness(Faction a, Faction b, Ideo ideo, Pawn pawn)
    {
        int initial = ColonyScope.Count(ideo,a);
        var other = new Ideo { id = 38 };
        Set(pawn.ideo,"ideo",other);
        Check(ColonyScope.Count(ideo,a)==initial-1 && ColonyScope.Count(other,a)==1, "follower counts reflect an ideology change immediately within the same tick");
        Set(pawn.ideo,"ideo",ideo); Set(pawn,"factionInt",b);
        Check(ColonyScope.Count(ideo,a)==initial-1 && ColonyScope.Count(ideo,b)==2, "follower counts reflect a faction change immediately within the same tick");
        Set(pawn,"factionInt",a);
        Check(ColonyScope.Count(ideo,a)==initial, "restoring the pawn restores the faction-specific count");
    }
    static bool RenderInterface(ref bool __result) { __result = renderInterface; return false; }
    static void TestRenderFollowerCounts(Faction a, Faction b, Ideo ideo, Pawn pawn)
    {
        var harmony = new Harmony("ideology.test.renderinterface");
        harmony.Patch(AccessTools.PropertyGetter(typeof(MP), nameof(MP.InInterface)), prefix:new HarmonyMethod(typeof(Program),nameof(RenderInterface)));
        var other = new Ideo { id = 39 };
        try
        {
            renderInterface=true;
            int before=pawnListReads;
            RenderFollowerCounts.Begin();
            Check(RenderFollowerCounts.Read(ideo,a)==2 && RenderFollowerCounts.Read(ideo,a)==2 && pawnListReads==before+1, "render-scope reads share one scan per ideology and faction");
            Check(RenderFollowerCounts.Read(ideo,b)==1 && pawnListReads==before+2, "render cache separates colony factions");
            RenderFollowerCounts.Begin(); RenderFollowerCounts.End();
            Check(RenderFollowerCounts.Read(ideo,a)==2 && pawnListReads==before+2, "nested render scopes preserve the outer cache");
            Set(pawn.ideo,"ideo",other); renderInterface=false;
            Check(RenderFollowerCounts.Read(ideo,a)==1 && pawnListReads==before+3, "simulation reads remain fresh even inside a render scope");
            RenderFollowerCounts.Invalidate(); renderInterface=true;
            Check(RenderFollowerCounts.Read(ideo,a)==1 && pawnListReads==before+4, "invalidated render reads see same-frame changes");
            RenderFollowerCounts.End(); Set(pawn.ideo,"ideo",ideo);
            RenderFollowerCounts.Begin();
            Check(RenderFollowerCounts.Read(ideo,a)==2 && pawnListReads==before+5, "a later render scope starts with fresh counts");
            RenderFollowerCounts.End();
        }
        finally { RenderFollowerCounts.End(); Set(pawn.ideo,"ideo",ideo); harmony.UnpatchAll(harmony.Id); }
    }
    static void BenchmarkFollowerCounts(Faction a, Faction b, Ideo ideo)
    {
        var before = new List<Pawn>(pawns); var other = new Ideo { id = 41 };
        for (int i=0; i<150; i++) Pawn(i%2==0 ? a : b, i%5==0 ? ideo : other, 10000+i);
        int Original(Ideo belief, Faction faction)
        {
            int n=0;
            foreach (var p in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive)
                if (p.Faction == faction && p.RaceProps.Humanlike && p.HostFaction == null && !p.InCryptosleep && !p.IsSlave && !p.IsQuestLodger() && p.Ideo == belief) n++;
            return n;
        }
        Check(Original(ideo,a)==ColonyScope.Count(ideo,a) && Original(other,b)==ColonyScope.Count(other,b), "reordered follower scan agrees with the previous eligibility rules");
        const int iterations=2000; int sum=0; var watch=System.Diagnostics.Stopwatch.StartNew();
        for(int i=0;i<iterations;i++) sum+=Original(ideo,a);
        watch.Stop(); long original=watch.ElapsedMilliseconds; watch.Restart();
        for(int i=0;i<iterations;i++) sum-=ColonyScope.Count(ideo,a);
        watch.Stop();
        Console.WriteLine("BENCH "+iterations+" mixed-ideology scans: previous="+original+" ms; reordered="+watch.ElapsedMilliseconds+" ms (headless fixture, not game TPS)");
        Check(sum==0,"follower scan benchmark retains exact counts");
        pawns.Clear(); pawns.AddRange(before);
    }
    static void TestRoleStateCountShortcuts(Faction faction, Ideo ideology, Pawn holder)
    {
        var definition = new PreceptDef { leaderRole=true, activationBelieverCount=3, deactivationBelieverCount=1 };
        var role = new Precept_RoleSingle { ideo=ideology, def=definition };
        role.chosenPawn = new IdeoRoleInstance(role);
        int before = pawnListReads;
        Check(new FactionRoleState(role,faction).active && pawnListReads==before, "leader role state requires no follower scan");
        definition.leaderRole=false; definition.activationBelieverCount=0;
        Check(new FactionRoleState(role,faction).active && pawnListReads==before, "zero activation threshold requires no follower scan");
        definition.activationBelieverCount=-1;
        Check(!new FactionRoleState(role,faction).active && pawnListReads==before, "inactive unassigned role with no activation threshold requires no scan");
        definition.activationBelieverCount=3;
        Check(!new FactionRoleState(role,faction).active && pawnListReads==before+1, "positive activation threshold still reads current followers");
        definition.activationBelieverCount=-1; role.chosenPawn.pawn=holder; Set(role,"active",true);
        Check(new FactionRoleState(role,faction).active && pawnListReads==before+2, "active held role still checks its deactivation threshold");
        var second=new Ideo { id=999 }; Set(holder.ideo,"ideo",second);
        Check(!new FactionRoleState(role,faction).active, "deactivation checks see follower changes immediately");
        Set(holder.ideo,"ideo",ideology);
        var data = IdeologyColonyData.Current; int savedStates = data.roles.Count; before = pawnListReads;
        Check(role.ChosenPawns().SequenceEqual(new[] { holder }) && pawnListReads == before, "reading an unstored legacy role holder avoids follower enumeration");
        Check(data.roles.Count == savedStates, "read-only role-holder enumeration does not create saved state");
    }
    static bool PawnList(ref List<Pawn> __result) { pawnListReads++; __result=pawns; return false; }
    static bool RemoveRoleBody(Ideo __instance, Precept precept)
    {
        removedHolders=((Precept_Role)precept).ChosenPawns().ToArray();
        ((List<Precept>)AccessTools.Field(typeof(Ideo),"precepts").GetValue(__instance)).Remove(precept);
        return false;
    }
    static void MaybeThrow() { if(failAssign)throw new InvalidOperationException("fixture assignment failure"); }
    static bool FixtureType(string __0,ref Type __result)
    {
        var type=typeof(IdeologyFactionFixMod).Assembly.GetType(__0,false);
        if(type==null)return true; __result=type; return false;
    }
    static bool Print(string text) { Console.WriteLine("GAME LOG: "+text); return false; }
    static bool Disabled(ref bool __result) { __result=false; return false; }
    static bool Skip() => false;
    static bool Valid(ref bool __result) { __result=true; return false; }
    sealed class DummyConnection:ConnectionBase { protected override void SendRaw(byte[] raw,bool reliable=true){} protected override void OnClose(ServerDisconnectPacket? packet){} }
}
