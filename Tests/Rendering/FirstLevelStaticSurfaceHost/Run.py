"""Compare static primitive surface conversions in an isolated frozen scene."""
import argparse
import datetime
import hashlib
import json
import os
from pathlib import Path
import shutil
import struct
import subprocess
import sys

ROOT=Path(__file__).resolve().parents[3]
TOOL=Path(__file__).resolve().parent
BASE=ROOT/"Out/FirstLevelReference-20261220-r05"
STAGE=BASE/"stage"
SANDBOX=ROOT/"Out/UnityReferenceSandbox-20261220-r01"
ORIGINAL=Path(r"D:\Unity\LUO")
UNITY=Path(r"D:\WeGameApps\Unity\Editor\6000.6.8f1\Editor\Unity.exe")
GRAPH=Path("ExternalPackages/GLTFUtility-master/GLTFUtility-master/Materials/URP/Standard (Metallic).shadergraph")

def sha(p):
    h=hashlib.sha256()
    with p.open("rb") as f:
        for b in iter(lambda:f.read(1024*1024),b""): h.update(b)
    return h.hexdigest()
def check(ok,msg):
    if not ok: raise ValueError(msg)
def load(p): return json.loads(p.read_text(encoding="utf-8-sig"))
def write(p,obj): p.write_text(json.dumps(obj,indent=2)+"\n",encoding="utf-8")
def png_size(p):
    with p.open("rb") as f: header=f.read(24)
    check(header[:8]==b"\x89PNG\r\n\x1a\n" and header[12:16]==b"IHDR","Invalid PNG")
    return struct.unpack(">II",header[16:24])
def metrics(a,b):
    check(len(a)==len(b)==640*360*3,"Image size")
    return {"meanAbsoluteRgb":[sum(abs(a[i+j]-b[i+j]) for i in range(0,len(a),3))/(640*360) for j in range(3)],
            "pixelsOver8":sum(max(abs(a[i+j]-b[i+j]) for j in range(3))>8 for i in range(0,len(a),3))}

def main():
    p=argparse.ArgumentParser();p.add_argument("--output",required=True,type=Path);a=p.parse_args();out=a.output.resolve()
    check(out.parent==(ROOT/"Out").resolve() and not out.exists(),"New Out child required")
    check(SANDBOX.resolve()!=ORIGINAL.resolve() and (SANDBOX/".luo-reference-sandbox").read_text().strip()=="LUO_REFERENCE_SANDBOX_V1" and UNITY.is_file(),"Invalid sandbox")
    base=load(BASE/"batch.json"); manifest=load(BASE/"sources.json"); info=load(BASE/"unity-info.json")
    check(sha(BASE/"sources.json")==base["sourceManifestSha256"],"Baseline manifest")
    def sources():
        result={}
        for name,h in manifest.items():
            check(sha(STAGE/name)==h.lower(),"Frozen source changed")
            result["frozen/"+name]=h.lower()
        for name,key in (("LuoCaptureNative.dll","captureSha256"),("LuoNative.dll","physicsSha256")):
            h=sha(BASE/"bin"/name);check(h==base[key].lower(),"Frozen native library changed");result["binary/"+name]=h
        for path in sorted(TOOL.iterdir()):
            if path.is_file(): result["tool/"+path.name]=sha(path)
        for name,h in base["unitySettingsAndScene"].items():
            for root in (ORIGINAL,SANDBOX): check(sha(root/name)==h,"Unity scene or settings changed")
            result["unity/"+name]=h
        check(sha(ORIGINAL/GRAPH)==sha(SANDBOX/GRAPH),"Generic shader graph differs")
        result["generic-shader-graph"]=sha(ORIGINAL/GRAPH)
        aggregate=hashlib.sha256()
        for item in info["assets"]:
            for suffix,key in (("","sha256"),(".meta","metaSha256")):
                h=item[key]
                if not h: continue
                for root in (ORIGINAL,SANDBOX): check(sha(root/(item["path"]+suffix))==h,"Unity dependency changed")
                aggregate.update(h.encode("ascii"))
        result["unity-dependency-aggregate"]=aggregate.hexdigest()
        return result
    before=sources();out.mkdir();write(out/"sources.json",before)
    report={"task":"R-FIRST-LEVEL-STATIC-SURFACES-20261220-01","time":datetime.datetime.now().astimezone().isoformat(),
            "sourceManifestSha256":sha(out/"sources.json"),"commands":[]}
    def save(): write(out/"batch.json",report)
    save()
    def run(label,cmd):
        cmd=list(map(str,cmd));print("RUN",label,flush=True);startup=None
        if os.name=="nt":
            startup=subprocess.STARTUPINFO();startup.dwFlags|=subprocess.STARTF_USESHOWWINDOW;startup.wShowWindow=subprocess.SW_HIDE
        with (out/(label+".log")).open("wb") as log: proc=subprocess.run(cmd,cwd=ROOT,stdout=log,stderr=subprocess.STDOUT,startupinfo=startup)
        try:
            after=sources(); changed=sorted(k for k in before.keys()|after.keys() if before.get(k)!=after.get(k))
        except (ValueError,OSError) as e: changed=[str(e)]
        report["commands"].append({"command":cmd,"exitCode":proc.returncode,"changedSources":changed,"log":label+".log"});save()
        print("EXIT",proc.returncode,"sourceChanges",len(changed),flush=True)
        check(proc.returncode==0 and not changed,label+" failed or source changed")
    run("build",["dotnet","build",TOOL/"StaticSurfaceHost.csproj","-c","Release","-p:LuoFrozenRoot="+str(STAGE),"--artifacts-path",out/"obj","-o",out/"bin"])
    maps=out/"maps";maps.mkdir()
    for src,dest in (("LuoFirstLevelStaticSurfaceBake.cs.template","LuoFirstLevelStaticSurfaceBake.cs"),("StaticSurfaceBake.shader.template","StaticSurfaceBake.shader")):
        installed=SANDBOX/"Assets/LuoReferenceTool/Editor"/dest
        if installed.exists(): check(sha(installed)==sha(TOOL/src),"Unrelated sandbox probe")
        else: shutil.copy2(TOOL/src,installed)
    run("unity",[UNITY,"-batchmode","-quit","-force-d3d11","-projectPath",SANDBOX,"-executeMethod","LuoFirstLevelStaticSurfaceBake.Run",
                 "-luoStaticSurfaceOutput",maps,"-logFile",out/"unity-editor.log"])
    surfaces=load(maps/"maps.json")["surfaces"];check(len(surfaces)==9 and len({s["name"] for s in surfaces})==9,"Surface count")
    map_hashes={"maps.json":sha(maps/"maps.json")}
    for surface in surfaces:
        for field in ("baseMap","normalMap","metalMap","occlusionMap"):
            name=surface[field]
            if name:
                check(Path(name).name==name and name.startswith("surface-") and name.endswith(".png"),"Invalid map name")
                w,h=png_size(maps/name);check(0<w<=8192 and 0<h<=8192,"Invalid map dimensions")
                map_hashes[name]=sha(maps/name)
    report["mapsSha256"]=map_hashes;save()
    shutil.copy2(BASE/"bin/LuoNative.dll",out/"bin/LuoNative.dll")
    run("native",["dotnet",out/"bin/StaticSurfaceHost.dll",STAGE/"Games/LUO/LUO.luoproject",BASE/"bin/LuoCaptureNative.dll",STAGE/"Engine/Shaders",out])
    check(all(sha(maps/n)==h for n,h in map_hashes.items()),"Maps changed during capture")
    sys.path.insert(0,str(STAGE/"Tests/Rendering/Capture"));from CompareCaptures import read_rgb
    def img(p): return read_rgb(p,640,360)
    check(img(out/"native-baseline.png")==img(BASE/"native.png"),"Native baseline changed")
    reference=img(BASE/"unity.png")
    modes=("no-normal","no-metal","no-base","no-ao","flip-normal","flip-x","flip-xy","half-normal","quarter-normal","flip-y-half")
    measurements={"baseline":metrics(img(out/"native-baseline.png"),reference),
        "converted":metrics(img(out/"native-converted.png"),reference)}
    for mode in modes: measurements[mode]=metrics(img(out/"variants"/(mode+".png")),reference)
    artifacts=[out/"native-baseline.png",out/"native-converted.png",out/"pose.json",*sorted((out/"variants").iterdir())]
    report.update(result="passed",metrics=measurements,
        artifacts={p.relative_to(out).as_posix():sha(p) for p in artifacts})
    save();print(json.dumps(report["metrics"]),flush=True)

if __name__=="__main__":
    try: main()
    except (OSError,ValueError,KeyError,subprocess.SubprocessError) as e: print("Static surface comparison stopped:",e,file=sys.stderr);sys.exit(1)
