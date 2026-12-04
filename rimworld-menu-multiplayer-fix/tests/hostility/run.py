from pathlib import Path
import subprocess
h=Path.home();p=Path(__file__).resolve().parents[2];d=Path(__file__).resolve().parent;tool=p.parent/'rimworld-filth-sync'
app=h/'Library/Application Support/Steam/steamapps/common/RimWorld/RimWorldMac.app';m=app/'Contents/Resources/Data/Managed';w=h/'Library/Application Support/Steam/steamapps/workshop/content/294100';ha=w/'2009463077/1.6/Assemblies/0Harmony.dll';api=w/'2606448745/1.6/Assemblies/0MultiplayerAPI.dll';po=w/'2664723367/1.6/Assemblies/PerformanceOptimizer.dll';dll=p/'Assemblies/MenuMultiplayerFix.dll'
csc=next((tool/'.tools/dotnet/sdk').glob('*/Roslyn/bincore/csc.dll'))
subprocess.run([str(tool/'.tools/dotnet/dotnet'),str(csc),'/nologo','/target:exe','/nostdlib+','/out:'+str(d/'Regression.exe'),*[('/reference:'+str(m/n)) for n in ['mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll','UnityEngine.CoreModule.dll']],'/reference:'+str(ha),'/reference:'+str(api),str(d/'Regression.cs')],check=True)
lib=next((app/'Contents').rglob('libmonobdwgc-2.0.dylib'));paths=':'.join(map(str,[m,ha.parent,dll.parent,api.parent,po.parent]))
for arch in ['arm64','x86_64']:
 exe=p/'tests/threshold'/('host-'+arch)
 r=subprocess.run([str(exe),str(lib),paths,str(d/'Regression.exe'),str(dll),str(api),str(po)],text=True,stdout=subprocess.PIPE,stderr=subprocess.STDOUT)
 (d/(arch+'.txt')).write_text(r.stdout);print(arch,r.returncode,r.stdout[-2500:]);r.check_returncode()
