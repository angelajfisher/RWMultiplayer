from pathlib import Path
import subprocess
h=Path.home();p=Path(__file__).resolve().parents[2];d=Path(__file__).resolve().parent;tool=p.parent/'rimworld-filth-sync'
app=h/'Library/Application Support/Steam/steamapps/common/RimWorld/RimWorldMac.app';m=app/'Contents/Resources/Data/Managed';w=h/'Library/Application Support/Steam/steamapps/workshop/content/294100';ha=w/'2009463077/1.6/Assemblies/0Harmony.dll';api=w/'2606448745/1.6/Assemblies/0MultiplayerAPI.dll';mp=app/'Mods/Multiplayer-macOS-native-tracing/AssembliesCustom/Multiplayer.dll';nice=w/'2664723367/1.6/Assemblies/PerformanceOptimizer.dll';dll=p/'Assemblies/MenuMultiplayerFix.dll'
csc=next((tool/'.tools/dotnet/sdk').glob('*/Roslyn/bincore/csc.dll'))
import json, shutil
fixture=d/'fixture';fixture.mkdir(exist_ok=True)
cecil=next((tool/'.tools/bin').rglob('Mono.Cecil.dll'))
refs=next((tool/'.tools/dotnet/packs/Microsoft.NETCore.App.Ref').glob('*/ref/net8.0'))
subprocess.run([str(tool/'.tools/dotnet/dotnet'),str(csc),'/nologo','/target:exe','/out:'+str(d/'Prepare.dll'),*[('/reference:'+str(x)) for x in refs.glob('*.dll')],'/reference:'+str(cecil),str(d/'Prepare.cs')],check=True)
shutil.copy2(cecil,d/'Mono.Cecil.dll')
(d/'Prepare.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'net8.0','framework':{'name':'Microsoft.NETCore.App','version':'8.0.0'}}}))
subprocess.run([str(tool/'.tools/dotnet/dotnet'),str(d/'Prepare.dll'),str(m/'Assembly-CSharp.dll'),str(fixture/'Assembly-CSharp.dll')],check=True)
subprocess.run([str(tool/'.tools/dotnet/dotnet'),str(csc),'/nologo','/target:exe','/nostdlib+','/out:'+str(d/'Regression.exe'),*[('/reference:'+str(m/n)) for n in ['mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll','UnityEngine.CoreModule.dll']],'/reference:'+str(ha),str(d/'Regression.cs')],check=True)
lib=next((app/'Contents').rglob('libmonobdwgc-2.0.dylib'));paths=':'.join(map(str,[fixture,m,ha.parent,dll.parent,api.parent,mp.parent,nice.parent]))
for arch in ['arm64','x86_64']:
 subprocess.run(['clang','-arch',arch,str(d/'host.c'),'-o',str(d/('host-'+arch))],check=True)
 r=subprocess.run([str(d/('host-'+arch)),str(lib),paths,str(d/'Regression.exe'),str(dll),str(api),str(mp),str(nice)],text=True,stdout=subprocess.PIPE,stderr=subprocess.STDOUT);(d/(arch+'.txt')).write_text(r.stdout);print(arch,r.returncode,r.stdout[-4500:]);r.check_returncode()
