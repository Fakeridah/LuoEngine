"""Check generic surface parameters in the first-level reference scene."""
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
BASE=ROOT/"Out/FirstLevelReference-20261220-r05"
TOOL=ROOT/"Tests/Rendering/FirstLevelSurfaceFactors"
TEMPLATE=TOOL/"LuoFirstLevelSurfaceFactors.cs.template"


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
            and SANDBOX.resolve()!=ORIGINAL.resolve() and UNITY.is_file(),"Invalid sandbox.")
    base=json.loads((BASE/"batch.json").read_text(encoding="utf-8-sig"))
    require(base["result"]=="passed","Invalid reference batch.")
    paths=[TEMPLATE,Path(__file__).resolve(),BASE/"batch.json",BASE/"unity.png",BASE/"native.png"]
    for name,digest in base["unitySettingsAndScene"].items():
        for project in (ORIGINAL,SANDBOX):
            path=project/name
            require(path.is_file() and sha(path)==digest,"Scene or project settings changed.")
            paths.append(path)
    reference=json.loads((BASE/"unity-info.json").read_text(encoding="utf-8-sig"))
    graph=Path("ExternalPackages/GLTFUtility-master/GLTFUtility-master/Materials/URP/Standard (Metallic).shadergraph")
    require(sha(ORIGINAL/graph)==sha(SANDBOX/graph),"Generic shader graph differs.")
    paths.extend((ORIGINAL/graph,SANDBOX/graph))
    def snapshot():
        result={str(p):sha(p) for p in paths}
        aggregate=hashlib.sha256()
        for item in reference["assets"]:
            for suffix,key in (("","sha256"),(".meta","metaSha256")):
                expected=item[key]
                if not expected: continue
                for project in (ORIGINAL,SANDBOX):
                    require(sha(project/(item["path"]+suffix))==expected,"Unity dependency changed.")
                aggregate.update(expected.encode("ascii"))
        result["unity-dependency-aggregate"]=aggregate.hexdigest()
        return result
    before=snapshot()
    out.mkdir()
    write(out/"sources.json",before)
    report={"task":"R-FIRST-LEVEL-SURFACE-FACTORS-20261220-01","sourceManifestSha256":sha(out/"sources.json")}
    def save(): write(out/"batch.json",report)
    save()
    installed=SANDBOX/"Assets/LuoReferenceTool/Editor/LuoFirstLevelSurfaceFactors.cs"
    if installed.exists(): require(sha(installed)==sha(TEMPLATE),"Sandbox probe differs.")
    else: shutil.copy2(TEMPLATE,installed)
    shutil.copy2(TEMPLATE,out/"LuoFirstLevelSurfaceFactors.cs.template")
    cmd=list(map(str,[UNITY,"-batchmode","-quit","-force-d3d11","-projectPath",SANDBOX,
        "-executeMethod","LuoFirstLevelSurfaceFactors.Run","-luoMaterialOutput",out/"materials.json",
        "-logFile",out/"unity-editor.log"]))
    startup=None
    if os.name=="nt":
        startup=subprocess.STARTUPINFO()
        startup.dwFlags|=subprocess.STARTF_USESHOWWINDOW
        startup.wShowWindow=subprocess.SW_HIDE
    print("RUN unity",flush=True)
    with (out/"unity.log").open("wb") as log:
        p=subprocess.run(cmd,stdout=log,stderr=subprocess.STDOUT,startupinfo=startup)
    changed=sorted(k for k,v in snapshot().items() if before.get(k)!=v)
    report.update(command=cmd,exitCode=p.returncode,changedSources=changed)
    save()
    require(p.returncode==0 and not changed,"Unity failed or sources changed.")
    data=json.loads((out/"materials.json").read_text(encoding="utf-8-sig"))
    require(len(data["objects"])==9,"Expected nine static surfaces.")
    report.update(result="passed",materialsSha256=sha(out/"materials.json"),
                  scope="Static surface scalar factors and texture presence only.")
    save()
    print("Generic material audit passed.",flush=True)
    return 0


if __name__=="__main__":
    try: sys.exit(main())
    except (OSError,ValueError,KeyError,subprocess.SubprocessError) as e:
        print("Material audit failed:",e,file=sys.stderr);sys.exit(1)
