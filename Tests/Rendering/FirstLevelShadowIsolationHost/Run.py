"""Isolate directional shadows in the frozen static-surface comparison."""
import argparse
import datetime
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import sys

ROOT=Path(__file__).resolve().parents[3]
TOOL=Path(__file__).resolve().parent
sys.path.insert(0,str(ROOT/"Tests/Rendering/FirstLevelStaticSurfaceHost"))
from Run import BASE,STAGE,SANDBOX,ORIGINAL,UNITY,GRAPH,sha,load,write,check,metrics
SBASE=ROOT/"Out/FirstLevelStaticSurface-20261220-r05"

def main():
    p=argparse.ArgumentParser();p.add_argument("--output",required=True,type=Path);a=p.parse_args();out=a.output.resolve()
    check(out.parent==(ROOT/"Out").resolve() and not out.exists(),"New Out child required")
    check(SANDBOX.resolve()!=ORIGINAL.resolve() and (SANDBOX/".luo-reference-sandbox").read_text().strip()=="LUO_REFERENCE_SANDBOX_V1" and UNITY.is_file(),"Invalid sandbox")
    surface=load(SBASE/"batch.json");base=load(BASE/"batch.json");manifest=load(BASE/"sources.json")
    check(sha(SBASE/"sources.json")==surface["sourceManifestSha256"] and sha(BASE/"sources.json")==base["sourceManifestSha256"],"Frozen manifests")
    def sources():
        result={}
        for n,h in manifest.items():
            check(sha(STAGE/n)==h.lower(),"Frozen source changed");result["frozen/"+n]=h.lower()
        for n,key in (("LuoCaptureNative.dll","captureSha256"),("LuoNative.dll","physicsSha256")):
            h=sha(BASE/"bin"/n);check(h==base[key].lower(),"Frozen binary");result["binary/"+n]=h
        for p in TOOL.iterdir():
            if p.is_file(): result["tool/"+p.name]=sha(p)
        for n,h in base["unitySettingsAndScene"].items():
            for root in (ORIGINAL,SANDBOX): check(sha(root/n)==h,"Unity setting")
            result["unity/"+n]=h
        h=sha(ORIGINAL/GRAPH);check(sha(SANDBOX/GRAPH)==h,"Shader graph");result["graph"]=h
        aggregate=hashlib.sha256()
        for item in load(BASE/"unity-info.json")["assets"]:
            for suffix,key in (("","sha256"),(".meta","metaSha256")):
                h=item[key]
                if not h: continue
                for root in (ORIGINAL,SANDBOX): check(sha(root/(item["path"]+suffix))==h,"Unity dependency")
                aggregate.update(h.encode("ascii"))
        result["unity-dependency-aggregate"]=aggregate.hexdigest()
        for n,h in surface["mapsSha256"].items():
            check(sha(SBASE/"maps"/n)==h,"Static map changed");result["map/"+n]=h
        for n in ("native-converted.png","pose.json","batch.json"):
            result["surface/"+n]=sha(SBASE/n)
        result["reference/unity.png"]=sha(BASE/"unity.png")
        helper=SANDBOX/"Assets/LuoReferenceTool/Editor/LuoReferenceCapture.cs"
        check(sha(helper)==manifest["Tests/Rendering/UnityReference/Editor/LuoReferenceCapture.cs"].lower(),"Unity helper")
        result["unity-helper"]=sha(helper)
        return result
    before=sources();out.mkdir();write(out/"sources.json",before)
    report={"task":"R-FIRST-LEVEL-SHADOW-ISOLATION-20261220-01","time":datetime.datetime.now().astimezone().isoformat(),
            "sourceManifestSha256":sha(out/"sources.json"),"commands":[]}
    def save(): write(out/"batch.json",report)
    def run(label,cmd):
        cmd=list(map(str,cmd)); print("RUN",label,flush=True);startup=None
        if os.name=="nt":
            startup=subprocess.STARTUPINFO();startup.dwFlags|=subprocess.STARTF_USESHOWWINDOW;startup.wShowWindow=subprocess.SW_HIDE
        with (out/(label+".log")).open("wb") as log: proc=subprocess.run(cmd,cwd=ROOT,stdout=log,stderr=subprocess.STDOUT,startupinfo=startup)
        try:
            after=sources();changed=sorted(k for k in before.keys()|after.keys() if before.get(k)!=after.get(k))
        except (OSError,ValueError) as e: changed=[str(e)]
        report["commands"].append({"command":cmd,"exitCode":proc.returncode,"changedSources":changed,"log":label+".log"});save()
        print("EXIT",proc.returncode,"sourceChanges",len(changed),flush=True)
        check(proc.returncode==0 and not changed,label+" failed or source changed")
    save()
    run("build",["dotnet","build",TOOL/"ShadowIsolationHost.csproj","-c","Release","-p:LuoFrozenRoot="+str(STAGE),"--artifacts-path",out/"obj","-o",out/"bin"])
    shutil.copy2(BASE/"bin/LuoNative.dll",out/"bin/LuoNative.dll")
    run("native",["dotnet",out/"bin/ShadowIsolationHost.dll",STAGE/"Games/LUO/LUO.luoproject",BASE/"bin/LuoCaptureNative.dll",STAGE/"Engine/Shaders",out,SBASE/"maps"])
    installed=SANDBOX/"Assets/LuoReferenceTool/Editor/LuoFirstLevelShadowIsolation.cs"
    template=TOOL/"LuoFirstLevelShadowIsolation.cs.template"
    if installed.exists(): check(sha(installed)==sha(template),"Unrelated sandbox probe")
    else: shutil.copy2(template,installed)
    run("unity",[UNITY,"-batchmode","-quit","-force-d3d11","-projectPath",SANDBOX,"-executeMethod","LuoFirstLevelShadowIsolation.Run",
                  "-luoShadowPose",SBASE/"pose.json","-luoShadowOutput",out,"-logFile",out/"unity-editor.log"])
    sys.path.insert(0,str(STAGE/"Tests/Rendering/Capture"));from CompareCaptures import read_rgb
    def img(p): return read_rgb(p,640,360)
    n,u=img(out/"native-shadow.png"),img(out/"unity-shadow.png")
    check(n==img(SBASE/"native-converted.png") and u==img(BASE/"unity.png") and u==img(out/"unity-restored.png"),"Baseline or restoration differs")
    nn,uu=img(out/"native-no-shadow.png"),img(out/"unity-no-shadow.png")
    files=("native-shadow.png","native-no-shadow.png","unity-shadow.png","unity-no-shadow.png","unity-restored.png","pose.json")
    report.update(result="passed",metrics={"shadow":metrics(n,u),"noShadow":metrics(nn,uu),
        "nativeShadowEffect":metrics(n,nn),"unityShadowEffect":metrics(u,uu)},artifacts={n:sha(out/n) for n in files})
    save();print(report["metrics"],flush=True)
if __name__=="__main__":
    try: main()
    except (OSError,ValueError,KeyError,subprocess.SubprocessError) as e: print("Shadow isolation stopped:",e,file=sys.stderr);sys.exit(1)
