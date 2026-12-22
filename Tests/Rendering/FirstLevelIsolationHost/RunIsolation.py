"""Isolate Unity scene geometry and post processing at a frozen first-level pose."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

ROOT=Path(__file__).resolve().parents[3]
ORIGINAL=Path(r"D:\Unity\LUO")
SANDBOX=ROOT/"Out/UnityReferenceSandbox-20261220-r01"
UNITY=Path(r"D:\WeGameApps\Unity\Editor\6000.6.8f1\Editor\Unity.exe")
BASE=ROOT/"Out/FirstLevelReference-20261220-r02"
TOOL=ROOT/"Tests/Rendering/FirstLevelIsolationHost"
TEMPLATE=TOOL/"LuoFirstLevelIsolationCapture.cs.template"
HELPER=ROOT/"Tests/Rendering/UnityReference/Editor/LuoReferenceCapture.cs"


def sha(path):
    h=hashlib.sha256()
    with path.open("rb") as f:
        for block in iter(lambda:f.read(1024*1024),b""): h.update(block)
    return h.hexdigest()


def require(ok,message):
    if not ok: raise ValueError(message)


def write(path,data):
    path.write_text(json.dumps(data,indent=2,ensure_ascii=False)+"\n",encoding="utf-8")


def main():
    parser=argparse.ArgumentParser()
    parser.add_argument("--output",type=Path,required=True)
    args=parser.parse_args()
    out=args.output.resolve()
    require(out.parent==(ROOT/"Out").resolve() and not out.exists(),"Output must be a new Out child.")
    require((SANDBOX/".luo-reference-sandbox").read_text().strip()=="LUO_REFERENCE_SANDBOX_V1"
            and SANDBOX.resolve()!=ORIGINAL.resolve() and UNITY.is_file(),"Invalid sandbox or Unity.")
    out.mkdir()
    report={"task":"R-FIRST-LEVEL-ISOLATION-20261220-01","commands":[]}
    def save(): write(out/"batch.json",report)
    def tracked():
        paths=[TEMPLATE,Path(__file__).resolve(),HELPER,ROOT/"Tests/Rendering/Capture/CompareCaptures.py",
               BASE/"batch.json",BASE/"pose.json",BASE/"native.png",BASE/"unity.png",BASE/"unity-info.json",
               SANDBOX/"Assets/LuoReferenceTool/Editor/LuoReferenceCapture.cs"]
        base=json.loads((BASE/"batch.json").read_text(encoding="utf-8-sig"))
        for name in base["unitySettingsAndScene"]:
            paths.extend([ORIGINAL/name,SANDBOX/name])
        info=json.loads((BASE/"unity-info.json").read_text(encoding="utf-8-sig"))
        for asset in info["assets"]:
            for suffix,field in (("","sha256"),(".meta","metaSha256")):
                if asset[field]:
                    name=asset["path"]+suffix
                    a,b=ORIGINAL/name,SANDBOX/name
                    require(a.is_file() and b.is_file() and sha(a)==asset[field] and sha(b)==asset[field],
                            "Unity asset changed: "+name)
                    paths.extend((a,b))
        return {str(p):sha(p) for p in paths}
    before=tracked()
    require(sha(HELPER)==sha(SANDBOX/"Assets/LuoReferenceTool/Editor/LuoReferenceCapture.cs"),
            "Unity helper differs.")
    write(out/"sources.json",before)
    report["sourceManifestSha256"]=sha(out/"sources.json")
    save()
    installed=SANDBOX/"Assets/LuoReferenceTool/Editor/LuoFirstLevelIsolationCapture.cs"
    if installed.exists(): require(sha(installed)==sha(TEMPLATE),"Unrelated sandbox probe exists.")
    else: shutil.copy2(TEMPLATE,installed)
    shutil.copy2(TEMPLATE,out/"LuoFirstLevelIsolationCapture.cs.template")
    cmd=list(map(str,[UNITY,"-batchmode","-quit","-force-d3d11","-projectPath",SANDBOX,
        "-executeMethod","LuoFirstLevelIsolationCapture.Run","-luoIsolationPose",BASE/"pose.json",
        "-luoIsolationOutput",out,"-logFile",out/"unity-editor.log"]))
    startup=None
    if os.name=="nt":
        startup=subprocess.STARTUPINFO()
        startup.dwFlags|=subprocess.STARTF_USESHOWWINDOW
        startup.wShowWindow=subprocess.SW_HIDE
    print("RUN unity",flush=True)
    with (out/"unity.log").open("wb") as log:
        p=subprocess.run(cmd,stdout=log,stderr=subprocess.STDOUT,startupinfo=startup)
    after=tracked()
    changed=sorted(n for n in before.keys()|after.keys() if before.get(n)!=after.get(n))
    report["commands"].append({"command":cmd,"exitCode":p.returncode,"changedSources":changed,"log":"unity.log"})
    save()
    require(p.returncode==0 and not changed,"Unity failed or source changed.")
    sys.path.insert(0,str(ROOT/"Tests/Rendering/Capture"))
    from CompareCaptures import read_rgb
    names=("normal.png","no-post.png","no-geometry.png","no-geometry-no-post.png")
    images={n:read_rgb(out/n,640,360) for n in names}
    images["baseline"]=read_rgb(BASE/"unity.png",640,360)
    def compare(a,b):
        return {"meanAbsoluteRgb":[sum(abs(a[i+j]-b[i+j]) for i in range(0,len(a),3))/(640*360)
                                   for j in range(3)],
                "pixelsOver8":sum(max(abs(a[i+j]-b[i+j]) for j in range(3))>8
                                  for i in range(0,len(a),3))}
    pairs=(("normal.png","baseline"),("normal.png","no-post.png"),
           ("normal.png","no-geometry.png"),("no-post.png","no-geometry-no-post.png"))
    report.update(result="passed",metrics={a+" vs "+b:compare(images[a],images[b]) for a,b in pairs},
        artifacts={n:sha(out/n) for n in (*names,"isolation-info.json")})
    save()
    print(json.dumps(report["metrics"]),flush=True)
    return 0


if __name__=="__main__":
    try: sys.exit(main())
    except (OSError,ValueError,KeyError,subprocess.SubprocessError) as e:
        print("First-level isolation failed:",e,file=sys.stderr);sys.exit(1)

