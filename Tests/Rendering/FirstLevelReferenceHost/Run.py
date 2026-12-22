"""Capture a first-level native frame and a matched Unity edit-mode reference."""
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
UNITY_SOURCE=Path(r"D:\Unity\LUO")
SANDBOX=ROOT/"Out/UnityReferenceSandbox-20261220-r01"
UNITY=Path(r"D:\WeGameApps\Unity\Editor\6000.6.8f1\Editor\Unity.exe")
BASE=ROOT/"Tests/Rendering/SpriteSliceHost/Evidence-2026-12-20-r07"
TOOL="Tests/Rendering/FirstLevelReferenceHost"
SETTINGS=("ProjectSettings/ProjectVersion.txt","ProjectSettings/GraphicsSettings.asset",
          "ProjectSettings/QualitySettings.asset","ProjectSettings/ProjectSettings.asset",
          "Packages/manifest.json","Packages/packages-lock.json")
IGNORED={"bin","obj","__pycache__",".git",".vs"}


def sha(path):
    h=hashlib.sha256()
    with path.open("rb") as f:
        for block in iter(lambda:f.read(1024*1024),b""): h.update(block)
    return h.hexdigest()


def require(ok,message):
    if not ok: raise ValueError(message)


def write(path,data):
    path.write_text(json.dumps(data,indent=2,ensure_ascii=False)+"\n",encoding="utf-8")


def source_files():
    paths={ROOT/"Apps/Player/RendererBridge.cs",
           ROOT/"Tests/Rendering/UnityReference/Editor/LuoReferenceCapture.cs",
           ROOT/"Tests/Rendering/Capture/CompareCaptures.py"}
    for name in ("Engine/Managed","Games/LUO","Engine/Native","Engine/Shaders",
                 "Engine/ThirdParty/SMAA",TOOL):
        base=ROOT/name
        paths.update(p for p in base.rglob("*") if p.is_file() and not IGNORED.intersection(p.relative_to(base).parts))
    baseline=json.loads((BASE/"sources.json").read_text(encoding="utf-8-sig"))
    paths.update(ROOT/n for n in baseline if n.startswith("ThirdParty/JoltPhysics-5.7.0/"))
    return {p.relative_to(ROOT).as_posix():sha(p) for p in sorted(paths)}


def main():
    parser=argparse.ArgumentParser()
    parser.add_argument("--output",type=Path,required=True)
    parser.add_argument("--task",required=True)
    args=parser.parse_args()
    out=args.output.resolve()
    require(out.parent==(ROOT/"Out").resolve() and not out.exists(),"Output must be a new direct child of Out.")
    require((SANDBOX/".luo-reference-sandbox").read_text().strip()=="LUO_REFERENCE_SANDBOX_V1","Invalid Unity sandbox.")
    require(SANDBOX.resolve()!=UNITY_SOURCE.resolve() and UNITY.is_file(),"Invalid Unity paths.")
    out.mkdir()
    before=source_files()
    write(out/"sources.json",before)
    report={"task":args.task,
        "time":datetime.datetime.now().astimezone().isoformat(),
        "sourceManifestSha256":sha(out/"sources.json"),"commands":[]}
    def save(): write(out/"batch.json",report)
    def check_current():
        now=source_files()
        return sorted(n for n in now.keys()|before.keys() if now.get(n)!=before.get(n))
    def run(label,command):
        cmd=list(map(str,command))
        print("RUN",label,flush=True)
        startup=None
        if os.name=="nt":
            startup=subprocess.STARTUPINFO()
            startup.dwFlags|=subprocess.STARTF_USESHOWWINDOW
            startup.wShowWindow=subprocess.SW_HIDE
        with (out/(label+".log")).open("wb") as log:
            process=subprocess.run(cmd,cwd=ROOT,stdout=log,stderr=subprocess.STDOUT,startupinfo=startup)
        changes=check_current()
        report["commands"].append({"command":cmd,"exitCode":process.returncode,
                                   "log":label+".log","changedSources":changes})
        save()
        print("EXIT",process.returncode,"sourceChanges",len(changes),flush=True)
        if process.returncode or changes:
            report["result"]="failed" if process.returncode else "source-drift"
            report["failureStep"]=label
            save()
            raise ValueError(label+" failed or sources changed.")
    save()
    baseline=json.loads((BASE/"sources.json").read_text(encoding="utf-8-sig"))
    native_prefix=("Engine/Native/","Engine/Shaders/","Engine/ThirdParty/SMAA/","ThirdParty/JoltPhysics-5.7.0/")
    mismatches=[n for n,h in baseline.items() if n.startswith(native_prefix) and before.get(n)!=h.lower()]
    require(not mismatches,"Native baseline source mismatch: "+str(mismatches[:10]))
    native_root=ROOT/"Out/SpriteSliceVerified-20261220-r07"
    native_info=json.loads((BASE/"run.json").read_text(encoding="utf-8-sig"))
    capture=native_root/"native/Release/LuoCaptureNative.dll"
    physics=native_root/"production-native/Release/LuoNative.dll"
    require(sha(capture)==native_info["captureNativeSha256"] and
            sha(physics)==native_info["productionNativeSha256"],"Native baseline binary mismatch.")
    report.update(captureSha256=sha(capture),physicsSha256=sha(physics),
                  nativeBaselineManifestSha256=sha(BASE/"sources.json"))
    reference_files=(*SETTINGS,"Assets/_Recovery/0.unity")
    settings={}
    for n in reference_files:
        a,b=UNITY_SOURCE/n,SANDBOX/n
        require(a.is_file() and b.is_file() and sha(a)==sha(b),"Unity source differs: "+n)
        settings[n]=sha(a)
    helper=SANDBOX/"Assets/LuoReferenceTool/Editor/LuoReferenceCapture.cs"
    require(sha(helper)==before["Tests/Rendering/UnityReference/Editor/LuoReferenceCapture.cs"],
            "Sandbox capture helper differs.")
    report["unitySettingsAndScene"]=settings
    stage=out/"stage"
    for n,h in before.items():
        target=stage/n
        target.parent.mkdir(parents=True,exist_ok=True)
        shutil.copy2(ROOT/n,target)
        require(sha(target)==h,"Copy changed: "+n)
    require(not check_current(),"Source changed during copy.")
    save()
    probe=stage/TOOL/"PoseHost.csproj"
    run("build",["dotnet","build",probe,"-c","Release","--artifacts-path",out/"obj","-o",out/"bin"])
    shutil.copy2(physics,out/"bin/LuoNative.dll")
    shutil.copy2(capture,out/"bin/LuoCaptureNative.dll")
    run("native",["dotnet",out/"bin/PoseHost.dll",stage/"Games/LUO/LUO.luoproject",
                   out/"bin/LuoCaptureNative.dll",stage/"Engine/Shaders",out])
    installed=SANDBOX/"Assets/LuoReferenceTool/Editor/LuoFirstLevelReferenceCapture.cs"
    template=stage/TOOL/"LuoFirstLevelReferenceCapture.cs.template"
    if installed.exists():
        require(sha(installed)==sha(template),"An unrelated sandbox probe already exists.")
    else:
        shutil.copy2(template,installed)
    run("unity",[UNITY,"-batchmode","-quit","-force-d3d11","-projectPath",SANDBOX,
        "-executeMethod","LuoFirstLevelReferenceCapture.Run","-luoFirstLevelPose",out/"pose.json",
        "-luoFirstLevelOutput",out,"-logFile",out/"unity-editor.log"])
    require((out/"unity.png").is_file() and (out/"unity-info.json").is_file(),"Unity output missing.")
    info=json.loads((out/"unity-info.json").read_text(encoding="utf-8-sig"))
    dependencies=[]
    for entry in info["assets"]:
        name=entry["path"]
        for suffix,field in (("","sha256"),(".meta","metaSha256")):
            expected=entry[field]
            a,b=UNITY_SOURCE/(name+suffix),SANDBOX/(name+suffix)
            if not expected:
                require(not a.exists() and not b.exists(),"Unity metadata differs: "+name)
                continue
            if not a.is_file() or not b.is_file() or sha(a)!=expected or sha(b)!=expected:
                dependencies.append(name+suffix)
    report["unityAssetCount"]=len(info["assets"])
    report["unityOtherDependencyCount"]=info["otherDependencyCount"]
    report["unityAssetDifferences"]=dependencies
    save()
    require(not dependencies,"Unity source assets differ: "+str(dependencies[:10]))
    for n,h in settings.items():
        require(sha(UNITY_SOURCE/n)==h and sha(SANDBOX/n)==h,"Unity settings changed: "+n)
    sys.path.insert(0,str(stage/"Tests/Rendering/Capture"))
    from CompareCaptures import read_rgb
    a,b=(read_rgb(out/name,640,360) for name in ("native.png","unity.png"))
    error=[sum(abs(a[i+j]-b[i+j]) for i in range(0,len(a),3))/(640*360) for j in range(3)]
    count=sum(max(abs(a[i+j]-b[i+j]) for j in range(3))>8 for i in range(0,len(a),3))
    report.update(result="passed",metrics={"meanAbsoluteRgb":error,"pixelsOver8":count},
        artifacts={n:sha(out/n) for n in ("pose.json","native.png","unity.png","unity-info.json")})
    save()
    print(json.dumps(report["metrics"]),flush=True)
    return 0


if __name__=="__main__":
    try: sys.exit(main())
    except (OSError,ValueError,KeyError,subprocess.SubprocessError) as e:
        print("First-level reference failed:",e,file=sys.stderr)
        sys.exit(1)

