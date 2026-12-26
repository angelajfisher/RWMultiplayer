using System;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Loader;
using HarmonyLib;
class Program {
 static bool mp;
 static bool FakeMP(ref bool __result) { __result=mp; return false; }
 static int Main() {
  var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Library/Application Support/Steam/steamapps/common/RimWorld");
  var dirs=new[]{Path.Combine(root,"RimWorld.app/Contents/MacOS"),Path.Combine(root,"Mods/Multiplayer/1.7/Assemblies"),Path.Combine(root,"Mods/Multiplayer/1.7/AssembliesCustom")};
  AssemblyLoadContext.Default.Resolving+=(ctx,name)=>{foreach(var d in dirs){var p=Path.Combine(d,name.Name+".dll");if(File.Exists(p))return ctx.LoadFromAssemblyPath(p);}return null;};
  var game=Assembly.LoadFrom(Path.Combine(dirs[0],"Assembly-CSharp.dll")); var api=Assembly.LoadFrom(Path.Combine(dirs[1],"0MultiplayerAPI.dll"));
  var addon=Assembly.LoadFrom(Path.GetFullPath("CustomAddons/PerformanceOptimizerMultiplayerFix/1.7/Assemblies/PerformanceOptimizerMultiplayerFix.dll"));
  var thing=game.GetType("Verse.Thing",true);var pawn=game.GetType("Verse.Pawn",true);
  var assembly=AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("FakeOptimizer"),AssemblyBuilderAccess.Run);var module=assembly.DefineDynamicModule("fake");
  var cache=module.DefineType("FakeCache",TypeAttributes.Public).CreateType();
  var type=module.DefineType("PerformanceOptimizer.Optimization_ForbidUtility_IsForbidden",TypeAttributes.Public|TypeAttributes.Abstract|TypeAttributes.Sealed);
  var pre=type.DefineMethod("Prefix",MethodAttributes.Public|MethodAttributes.Static,typeof(bool),new[]{thing,pawn,cache.MakeByRefType(),typeof(bool).MakeByRefType()});pre.DefineParameter(3,ParameterAttributes.Out,"__state");
  var il=pre.GetILGenerator();il.Emit(OpCodes.Ldarg_2);il.Emit(OpCodes.Ldnull);il.Emit(OpCodes.Stind_Ref);il.Emit(OpCodes.Ldarg_3);il.Emit(OpCodes.Ldc_I4_0);il.Emit(OpCodes.Stind_I1);il.Emit(OpCodes.Ldc_I4_0);il.Emit(OpCodes.Ret);
  var post=type.DefineMethod("Postfix",MethodAttributes.Public|MethodAttributes.Static,typeof(void),new[]{cache,typeof(bool).MakeByRefType()});il=post.GetILGenerator();il.Emit(OpCodes.Ldarg_1);il.Emit(OpCodes.Ldc_I4_0);il.Emit(OpCodes.Stind_I1);il.Emit(OpCodes.Ret);
  var opt=type.CreateType();var original=AccessTools.DeclaredMethod(opt,"Prefix");var originalPost=AccessTools.DeclaredMethod(opt,"Postfix");
  object[] args={null,null,null,true}; if((bool)original.Invoke(null,args) || (bool)args[3])throw new Exception("baseline did not return cached false");Console.WriteLine("PASS reproduced cached false before bypass");
  var h=new Harmony("test.forbidden.bypass");h.Patch(AccessTools.PropertyGetter(api.GetType("Multiplayer.API.MP",true),"IsInMultiplayer"),prefix:new HarmonyMethod(typeof(Program),nameof(FakeMP)));
  var patch=addon.GetType("PerformanceOptimizerMultiplayerFix.ForbiddenCachePatch",true);patch.GetMethod("Install",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{h});
  mp=true;args=new object[]{null,null,null,false};if(!(bool)original.Invoke(null,args))throw new Exception("multiplayer should run fresh check");object[] after={null,true};originalPost.Invoke(null,after);if(!(bool)after[1])throw new Exception("postfix overwrote fresh value");Console.WriteLine("PASS multiplayer bypasses cache prefix and postfix");
  mp=false;args=new object[]{null,null,null,true};if((bool)original.Invoke(null,args)||(bool)args[3])throw new Exception("single-player cache changed");Console.WriteLine("PASS single-player cache retained");return 0;
 }
}
