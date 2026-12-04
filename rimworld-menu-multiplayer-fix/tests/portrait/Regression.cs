using System;
using System.Collections.Generic;
using System.Reflection;
using MenuMultiplayerFix;
namespace Multiplayer.API { public static class MP { public static bool IsInMultiplayer; } }
namespace UnityEngine { public struct Color {} }
namespace Verse {
 public class Pawn {}
 public static class Log { public static void Message(string s) {} }
 public static class Rand {
  public static int Value; public static Stack<int> States = new();
  public static void PushState() => States.Push(Value);
  public static void PopState() => Value=States.Pop();
 }
}
namespace HarmonyLib {
 public static class Priority { public const int First=800, Last=0; }
 public class HarmonyMethod { public int priority; public HarmonyMethod(Type t,string n) {} }
 public class Harmony { public void Patch(MethodInfo m,HarmonyMethod prefix=null,HarmonyMethod finalizer=null) {} }
 public static class AccessTools {
  public static Type TypeByName(string s)=>null;
  public static MethodInfo DeclaredMethod(Type t,string n,Type[] p)=>t.GetMethod(n,p);
 }
}
class Program {
 static void Check(bool ok,string what) { if(!ok) throw new Exception(what); }
 static void Main() {
  Multiplayer.API.MP.IsInMultiplayer=true;
  Verse.Rand.Value=100;
  RomancePortraitPatch.Prefix(out var state); Verse.Rand.Value+=7;
  RomancePortraitPatch.Finalizer(ref state);
  Check(Verse.Rand.Value==100 && Verse.Rand.States.Count==0,"cache miss restores RNG");
  RomancePortraitPatch.Finalizer(ref state);
  Check(Verse.Rand.States.Count==0,"repeated finalization safe");
  RomancePortraitPatch.Prefix(out state);
  RomancePortraitPatch.Prefix(out var nested); Verse.Rand.Value++;
  RomancePortraitPatch.Finalizer(ref nested); RomancePortraitPatch.Finalizer(ref state);
  Check(Verse.Rand.Value==100 && Verse.Rand.States.Count==0,"nested rendering");
  var error=new Exception("render failure"); Exception seen=null;
  try { RomancePortraitPatch.Prefix(out state); try { Verse.Rand.Value++; throw error; } finally { RomancePortraitPatch.Finalizer(ref state); } }
  catch(Exception e) { seen=e; }
  Check(ReferenceEquals(error,seen) && Verse.Rand.Value==100,"exception propagated and RNG restored");
  RomancePortraitPatch.Prefix(out state); RomancePortraitPatch.Finalizer(ref state);
  Check(Verse.Rand.Value==100,"cache hit same outcome");
  Multiplayer.API.MP.IsInMultiplayer=false;
  RomancePortraitPatch.Prefix(out state); Verse.Rand.Value++;
  RomancePortraitPatch.Finalizer(ref state);
  Check(Verse.Rand.Value==101 && Verse.Rand.States.Count==0,"singleplayer unchanged");
  Console.WriteLine("6 portrait RNG regression checks passed (stub engine; no Harmony injection).");
 }
}
