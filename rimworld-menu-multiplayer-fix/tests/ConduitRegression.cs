using System;
using System.Collections.Generic;
using MenuMultiplayerFix;
using Verse;
namespace Verse {
 public class BuildableDef { }
 public class ThingDef : BuildableDef {
  public ModContentPack modContentPack; public Type thingClass; public IntVec3 size = new IntVec3(1,1);
  public List<DefModExtension> modExtensions; public BuildingProperties building;
  public bool IsBlueprint, IsFrame; public object terrainAffordanceNeeded; public ThingDef frameDef, blueprintDef;
 }
 public class DefModExtension {} public class ModContentPack { public string PackageId; }
 public class TerrainDef { public bool IsWater; public Traversability passability; public string defName; public List<object> affordances = new List<object>(); }
 public enum Traversability { Standable, Impassable }
 public class BuildingProperties { public bool isPowerConduit; }
 public struct IntVec3 { public int x,z; public IntVec3(int x,int z) {this.x=x;this.z=z;} }
 public class Thing { public ThingDef def; public IntVec3 Position; }
 public class Building : Thing { }
 public class EdificeGrid {
  public Building Slot; public Building this[IntVec3 c] => Slot;
  public void Register(Building ed) { if (ConduitTerraformPatch.GridBefore(this,ed)) Slot=ed; }
  public void DeRegister(Building ed) { if (ConduitTerraformPatch.GridBefore(this,ed)) Slot=null; }
 }
 public static class DefDatabase<T> { public static List<T> AllDefsListForReading = new List<T>(); }
 public static class Log {public static void Message(string s) {} }
 public static class GenSpawn {public static bool SpawningWipes(BuildableDef a,BuildableDef b) => true;}
}
namespace RimWorld {public static class GenConstruct {public static bool BlocksConstruction(Thing a,Thing b) => true;}}
namespace RFF_Code {public class Building_Terraform {} public class Terraformer : DefModExtension {public TerrainDef result; public ThingDef thingResult;}}
class ConduitRegression {
 static int checks;
 static void Check(bool v,string message) {checks++;if(!v)throw new Exception(message);}
 static ThingDef Terraform(TerrainDef result,ThingDef product=null) {
  var d=new ThingDef {modContentPack=new ModContentPack {PackageId="jamaicancastle.rf.fertilefields"},thingClass=typeof(RFF_Code.Building_Terraform),modExtensions=new List<DefModExtension>{new RFF_Code.Terraformer{result=result,thingResult=product}},frameDef=new ThingDef{IsFrame=true},blueprintDef=new ThingDef{IsBlueprint=true}};
  DefDatabase<ThingDef>.AllDefsListForReading.Add(d);return d;
 }
 static void Main() {
  object light=new object(); var ground=new TerrainDef{defName="RockySoil",affordances=new List<object>{light}};
  var conduit=new ThingDef{building=new BuildingProperties{isPowerConduit=true},terrainAffordanceNeeded=light};
  var wall=new ThingDef{building=new BuildingProperties()};
  DefDatabase<ThingDef>.AllDefsListForReading.Add(conduit);DefDatabase<ThingDef>.AllDefsListForReading.Add(wall);
  var earth=Terraform(ground);var water=Terraform(new TerrainDef{IsWater=true});var impassable=Terraform(new TerrainDef{passability=Traversability.Impassable});
  var unsupported=Terraform(new TerrainDef{defName="Unsupported"});var dynamicRock=Terraform(new TerrainDef{defName="Granite_Rough"});var product=Terraform(ground,wall);
  var foreign=Terraform(ground);foreign.modContentPack.PackageId="other";var large=Terraform(ground);large.size=new IntVec3(2,1);
  ConduitTerraformPatch.Configure();
  foreach(var d in new[]{earth,earth.blueprintDef,earth.frameDef}) {
   Check(ConduitTerraformPatch.Preserves(d,conduit),"Conduit not protected in lifecycle");
   bool blocked=true;ConduitTerraformPatch.BlocksAfter(new Thing{def=d},new Thing{def=conduit},ref blocked);Check(!blocked,"Uninstall still issued");
   bool wipes=true;ConduitTerraformPatch.WipesAfter(d,conduit,ref wipes);Check(!wipes,"Spawn still wipes conduit");
   bool wallBlocks=true;ConduitTerraformPatch.BlocksAfter(new Thing{def=d},new Thing{def=wall},ref wallBlocks);Check(wallBlocks,"Wall restriction lost");
  }
  foreach(var d in new[]{water,impassable,unsupported,dynamicRock,product,foreign,large,wall}) Check(!ConduitTerraformPatch.Preserves(d,conduit),"Unsafe/unrelated exemption");
  Check(!ConduitTerraformPatch.Preserves(conduit,earth),"Reverse placement changed");
  var grid=new EdificeGrid();var cable=new Building{def=conduit};grid.Register(cable);
  foreach(var d in new[]{earth.frameDef,earth}) {var temporary=new Building{def=d};grid.Register(temporary);Check(grid.Slot==cable,"Conduit registration overwritten");grid.DeRegister(temporary);Check(grid.Slot==cable,"Conduit registration erased");}
  // Loading in the opposite order must converge to the same conduit slot.
  var frame=new Building{def=earth.frameDef};grid=new EdificeGrid();grid.Register(frame);grid.Register(cable);grid.DeRegister(frame);Check(grid.Slot==cable,"Reload order breaks grid");
  grid=new EdificeGrid();grid.Register(frame);Check(grid.Slot==frame,"Empty cell behavior changed");grid.DeRegister(frame);Check(grid.Slot==null,"Normal frame cleanup changed");
  grid.Register(cable);grid.DeRegister(cable);Check(grid.Slot==null,"Explicit conduit removal blocked");
  Console.WriteLine($"PASS: {checks} production-policy and modeled lifecycle checks. Harmony injection and real game power-network behavior require in-game validation.");
 }
}
