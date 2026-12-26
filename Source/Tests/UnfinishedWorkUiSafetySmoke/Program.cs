using System;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using System.Runtime.Serialization;
using HarmonyLib;
class Program {
 static bool ui;
 static bool FakeInterface(ref bool __result){__result=ui;return false;}
 static int Main(){
  string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Library/Application Support/Steam/steamapps/common/RimWorld");
  string[] dirs={Path.Combine(root,"RimWorld.app/Contents/MacOS"),Path.Combine(root,"Mods/Multiplayer/1.7/Assemblies"),Path.GetFullPath("1.7/AssembliesCustom")};
  AssemblyLoadContext.Default.Resolving+=(ctx,n)=>{foreach(string d in dirs){string p=Path.Combine(d,n.Name+".dll");if(File.Exists(p))return ctx.LoadFromAssemblyPath(p);}return null;};
  var g=Assembly.LoadFrom(Path.Combine(dirs[0],"Assembly-CSharp.dll"));var mp=Assembly.LoadFrom(Path.Combine(dirs[2],"Multiplayer.dll"));
  var uft=g.GetType("Verse.UnfinishedThing",true);var bill=g.GetType("RimWorld.Bill_ProductionWithUft",true);
  var unfinished=FormatterServices.GetUninitializedObject(uft);var b=FormatterServices.GetUninitializedObject(bill);
  var bound=AccessTools.Field(bill,"boundUftInt");var reverse=AccessTools.Field(uft,"boundBillInt");
  var worker=AccessTools.PropertyGetter(bill,"BoundWorker");var binding=AccessTools.PropertyGetter(uft,"BoundBill");
  bound.SetValue(b,unfinished);worker.Invoke(b,null);if(bound.GetValue(b)!=null)throw new Exception("baseline worker getter did not clear");
  reverse.SetValue(unfinished,b);AccessTools.Field(g.GetType("RimWorld.Bill",true),"deleted").SetValue(b,true);binding.Invoke(unfinished,null);if(reverse.GetValue(unfinished)!=null)throw new Exception("baseline bill getter did not clear");
  Console.WriteLine("PASS reproduced both UI getter mutations before fix");
  var h=new Harmony("test.unfinished.ui");h.Patch(AccessTools.PropertyGetter(mp.GetType("Multiplayer.Client.Multiplayer",true),"InInterface"),prefix:new HarmonyMethod(typeof(Program),nameof(FakeInterface)));
  foreach(var pair in new[]{(worker,"Multiplayer.Client.BoundWorkerUiSafety"),(binding,"Multiplayer.Client.BoundBillUiSafety")}){
   var t=mp.GetType(pair.Item2,true);h.Patch(pair.Item1,prefix:new HarmonyMethod(AccessTools.DeclaredMethod(t,"Prefix")),finalizer:new HarmonyMethod(AccessTools.DeclaredMethod(t,"Finalizer")));
  }
  ui=true;bound.SetValue(b,unfinished);if(worker.Invoke(b,null)!=null||!ReferenceEquals(bound.GetValue(b),unfinished))throw new Exception("UI worker binding mutated");
  reverse.SetValue(unfinished,b);if(binding.Invoke(unfinished,null)!=null||!ReferenceEquals(reverse.GetValue(unfinished),b))throw new Exception("UI bill binding mutated");Console.WriteLine("PASS UI reads preserve both bindings");
  ui=false;worker.Invoke(b,null);binding.Invoke(unfinished,null);if(bound.GetValue(b)!=null||reverse.GetValue(unfinished)!=null)throw new Exception("simulation cleanup changed");Console.WriteLine("PASS simulation cleanup retained");return 0;
 }
}
