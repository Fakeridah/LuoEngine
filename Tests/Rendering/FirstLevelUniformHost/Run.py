"""Compare a uniform static surface in an isolated frozen first-level scene."""
import argparse
import datetime
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

ROOT=Path(__file__).resolve().parents[3]
TOOL=Path(__file__).resolve().parent
BASE=ROOT/"Out/FirstLevelReference-20261220-r05"
STAGE=BASE/"stage"
SANDBOX=ROOT/"Out/UnityReferenceSandbox-20261220-r01"
ORIGINAL=Path(r"D:\Unity\LUO")
UNITY=Path(r"D:\WeGameApps\Unity\Editor\6000.6.8f1\Editor\Unity.exe")

def sha(path):
    h=hashlib.sha256()
    with path.open("rb") as f:
        for block in iter(lambda:f.read(1024*1024),b""): h.update(block)
    return h.hexdigest()

def require(test,message):
    if not test: raise ValueError(message)

def write(path,data):
    path.write_text(json.dumps(data,indent=2,ensure_ascii=False)+"\n",encoding="utf-8")

def metrics(a,b):
    require(len(a)==len(b)==640*360*3,"Invalid image size")
    return {"meanAbsoluteRgb":[sum(abs(a[i+j]-b[i+j]) for i in range(0,len(a),3))/(640*360) for j in range(3)],
            "pixelsOver8":sum(max(abs(a[i+j]-b[i+j]) for j in range(3))>8 for i in range(0,len(a),3))}

def main():
    parser=argparse.ArgumentParser(); parser.add_argument("--output",type=Path,required=True); args=parser.parse_args()
    out=args.output.resolve()
    require(out.parent==(ROOT/"Out").resolve() and not out.exists(),"New direct Out child required")
    require(SANDBOX.resolve()!=ORIGINAL.resolve() and (SANDBOX/".luo-reference-sandbox").read_text().strip()=="LUO_REFERENCE_SANDBOX_V1" and UNITY.is_file(),"Invalid isolated Unity")
    out.mkdir()
    report={"task":"R-FIRST-LEVEL-UNIFORM-20261220-01","time":datetime.datetime.now().astimezone().isoformat(),"commands":[]}
    def save(): write(out/"batch.json",report)
    base=json.loads((BASE/"batch.json").read_text(encoding="utf-8-sig"))
    require(sha(BASE/"sources.json")==base["sourceManifestSha256"],"Frozen manifest mismatch")
    manifest=json.loads((BASE/"sources.json").read_text(encoding="utf-8-sig"))
    binaries={BASE/"bin/LuoCaptureNative.dll":base["captureSha256"],BASE/"bin/LuoNative.dll":base["physicsSha256"]}
    reference=json.loads((BASE/"unity-info.json").read_text(encoding="utf-8-sig"))
    def sources():
        result={}
        for name,expected in manifest.items():
            path=STAGE/name
            require(path.is_file() and sha(path)==expected.lower(),"Frozen source mismatch")
            result["frozen/"+name]=expected.lower()
        for path,expected in binaries.items():
            require(sha(path)==expected.lower(),"Frozen native library mismatch")
            result["binary/"+path.name]=expected.lower()
        for path in sorted(TOOL.iterdir()):
            if path.is_file(): result["tool/"+path.name]=sha(path)
        for name,expected in base["unitySettingsAndScene"].items():
            for root in (ORIGINAL,SANDBOX):
                require(sha(root/name)==expected,"Unity scene or settings changed")
            result["unity-setting/"+name]=expected
        # Verify the previously recorded scene dependencies without exporting their identities.
        aggregate=hashlib.sha256()
        for item in reference["assets"]:
            for suffix,key in (("","sha256"),(".meta","metaSha256")):
                expected=item[key]
                if not expected: continue
                for root in (ORIGINAL,SANDBOX):
                    require(sha(root/(item["path"]+suffix))==expected,"Unity dependency changed")
                aggregate.update(expected.encode("ascii"))
        result["unity-dependency-aggregate"]=aggregate.hexdigest()
        helper=SANDBOX/"Assets/LuoReferenceTool/Editor/LuoReferenceCapture.cs"
        require(sha(helper)==manifest["Tests/Rendering/UnityReference/Editor/LuoReferenceCapture.cs"].lower(),"Unity helper mismatch")
        result["unity-helper"]=sha(helper)
        return result
    before=sources(); write(out/"sources.json",before)
    report["sourceManifestSha256"]=sha(out/"sources.json"); save()
    def run(label,command):
        cmd=list(map(str,command)); print("RUN",label,flush=True)
        startup=None
        if os.name=="nt":
            startup=subprocess.STARTUPINFO(); startup.dwFlags|=subprocess.STARTF_USESHOWWINDOW; startup.wShowWindow=subprocess.SW_HIDE
        with (out/(label+".log")).open("wb") as log:
            p=subprocess.run(cmd,cwd=ROOT,stdout=log,stderr=subprocess.STDOUT,startupinfo=startup)
        try:
            after=sources(); changed=sorted(k for k in before.keys()|after.keys() if before.get(k)!=after.get(k))
        except (OSError,ValueError) as e: changed=[str(e)]
        report["commands"].append({"command":cmd,"exitCode":p.returncode,"changedSources":changed,"log":label+".log"}); save()
        print("EXIT",p.returncode,"sourceChanges",len(changed),flush=True)
        require(p.returncode==0 and not changed,label+" failed or source changed")
    run("build",["dotnet","build",TOOL/"UniformHost.csproj","-c","Release","-p:LuoFrozenRoot="+str(STAGE),"--artifacts-path",out/"obj","-o",out/"bin"])
    shutil.copy2(BASE/"bin/LuoNative.dll",out/"bin/LuoNative.dll")
    run("native",["dotnet",out/"bin/UniformHost.dll",STAGE/"Games/LUO/LUO.luoproject",BASE/"bin/LuoCaptureNative.dll",STAGE/"Engine/Shaders",out])
    for src,dest in (("LuoFirstLevelUniformCapture.cs.template","LuoFirstLevelUniformCapture.cs"),
                     ("UniformReadColor.shader.template","UniformReadColor.shader")):
        installed=SANDBOX/"Assets/LuoReferenceTool/Editor"/dest
        if installed.exists(): require(sha(installed)==sha(TOOL/src),"Unrelated sandbox probe exists")
        else: shutil.copy2(TOOL/src,installed)
    run("unity",[UNITY,"-batchmode","-quit","-force-d3d11","-projectPath",SANDBOX,"-executeMethod","LuoFirstLevelUniformCapture.Run",
                 "-luoUniformPose",out/"pose.json","-luoUniformOutput",out,"-logFile",out/"unity-editor.log"])
    sys.path.insert(0,str(STAGE/"Tests/Rendering/Capture"))
    from CompareCaptures import read_rgb
    def image(path): return read_rgb(path,640,360)
    require(image(out/"native-baseline.png")==image(BASE/"native.png"),"Native baseline changed")
    require(image(out/"unity-baseline.png")==image(BASE/"unity.png"),"Unity baseline changed")
    names=("native-baseline.png","unity-baseline.png","native-uniform.png","unity-uniform.png","pose.json","unity-info.json")
    report.update(result="passed",metrics={"baseline":metrics(image(out/names[0]),image(out/names[1])),
        "uniform":metrics(image(out/names[2]),image(out/names[3]))},artifacts={n:sha(out/n) for n in names})
    save(); print(json.dumps(report["metrics"]),flush=True)

if __name__=="__main__":
    try: main()
    except (OSError,ValueError,KeyError,subprocess.SubprocessError) as e:
        print("Uniform comparison stopped:",e,file=sys.stderr); sys.exit(1)

