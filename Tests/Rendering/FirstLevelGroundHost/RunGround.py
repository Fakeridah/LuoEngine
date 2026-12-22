"""Read the original ground surface at the frozen first-level camera position."""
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
TOOL=ROOT/"Tests/Rendering/FirstLevelGroundHost"
TEMPLATE=TOOL/"LuoFirstLevelGroundCapture.cs.template"


def sha(path):
    h=hashlib.sha256()
    with path.open("rb") as f:
        for block in iter(lambda:f.read(1024*1024),b""): h.update(block)
    return h.hexdigest()


def require(ok,message):
    if not ok: raise ValueError(message)


def write(path,data):
    path.write_text(json.dumps(data,indent=2,ensure_ascii=False)+"\n",encoding="utf-8")


def tracked():
    paths=[TEMPLATE,Path(__file__).resolve(),BASE/"batch.json",BASE/"pose.json",BASE/"unity-info.json",
           BASE/"stage/Games/LUO/Levels/FirstLevel.json",
           ROOT/"Tests/Rendering/UnityReference/Editor/LuoReferenceCapture.cs",
           SANDBOX/"Assets/LuoReferenceTool/Editor/LuoReferenceCapture.cs"]
    batch=json.loads((BASE/"batch.json").read_text(encoding="utf-8-sig"))
    for name in batch["unitySettingsAndScene"]:
        paths.extend((ORIGINAL/name,SANDBOX/name))
    info=json.loads((BASE/"unity-info.json").read_text(encoding="utf-8-sig"))
    for item in info["assets"]:
        for suffix,field in (("","sha256"),(".meta","metaSha256")):
            if item[field]:
                name=item["path"]+suffix
                for base in (ORIGINAL,SANDBOX):
                    p=base/name
                    require(p.is_file() and sha(p)==item[field],"Unity dependency changed.")
                    paths.append(p)
    return {str(p):sha(p) for p in paths}


def main():
    parser=argparse.ArgumentParser()
    parser.add_argument("--output",type=Path,required=True)
    args=parser.parse_args()
    out=args.output.resolve()
    require(out.parent==(ROOT/"Out").resolve() and not out.exists(),"Output must be a new Out child.")
    require((SANDBOX/".luo-reference-sandbox").read_text().strip()=="LUO_REFERENCE_SANDBOX_V1"
            and SANDBOX.resolve()!=ORIGINAL.resolve() and UNITY.is_file(),"Invalid sandbox or Unity.")
    out.mkdir()
    before=tracked()
    write(out/"sources.json",before)
    report={"task":"R-FIRST-LEVEL-GROUND-20261220-05","sourceManifestSha256":sha(out/"sources.json")}
    def save(): write(out/"batch.json",report)
    save()
    installed=SANDBOX/"Assets/LuoReferenceTool/Editor/LuoFirstLevelGroundCapture.cs"
    if installed.exists(): require(sha(installed)==sha(TEMPLATE),"Unrelated sandbox probe exists.")
    else: shutil.copy2(TEMPLATE,installed)
    shutil.copy2(TEMPLATE,out/"LuoFirstLevelGroundCapture.cs.template")
    cmd=list(map(str,[UNITY,"-batchmode","-quit","-force-d3d11","-projectPath",SANDBOX,
        "-executeMethod","LuoFirstLevelGroundCapture.Run","-luoGroundPose",BASE/"pose.json",
        "-luoGroundOutput",out/"ground.json","-logFile",out/"unity-editor.log"]))
    startup=None
    if os.name=="nt":
        startup=subprocess.STARTUPINFO()
        startup.dwFlags|=subprocess.STARTF_USESHOWWINDOW
        startup.wShowWindow=subprocess.SW_HIDE
    print("RUN unity",flush=True)
    with (out/"unity.log").open("wb") as log:
        p=subprocess.run(cmd,stdout=log,stderr=subprocess.STDOUT,startupinfo=startup)
    after=tracked()
    changes=sorted(k for k in before.keys()|after.keys() if before.get(k)!=after.get(k))
    report.update(command=cmd,exitCode=p.returncode,changedSources=changes)
    save()
    require(p.returncode==0 and not changes,"Unity failed or sources changed.")
    surface=json.loads((out/"ground.json").read_text(encoding="utf-8-sig"))
    ground=json.loads((BASE/"stage/Games/LUO/Levels/FirstLevel.json").read_text(encoding="utf-8-sig"))["objects"][0]
    require(abs(ground["position"]["y"])<.1,"Frozen ground input not at expected height.")
    report.update(result="passed",groundInput=ground["material"],groundSha256=sha(out/"ground.json"),
                  surfaceCount=len(surface["surfaces"]))
    save()
    print("Ground sample recorded.",flush=True)
    return 0


if __name__=="__main__":
    try: sys.exit(main())
    except (OSError,ValueError,KeyError,subprocess.SubprocessError) as e:
        print("Ground sampling failed:",e,file=sys.stderr);sys.exit(1)

