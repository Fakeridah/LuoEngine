"""Measure generic GLTF and URP material responses using synthetic inputs only."""
import argparse
import datetime
import hashlib
import json
import math
import os
from pathlib import Path
import shutil
import subprocess
import sys
from GraphAudit import GRAPH_REL, audit

ROOT=Path(__file__).resolve().parents[3]
TOOL=Path(__file__).resolve().parent
SANDBOX=ROOT/"Out/UnityReferenceSandbox-20261220-r01"
ORIGINAL=Path(r"D:\Unity\LUO")
UNITY=Path(r"D:\WeGameApps\Unity\Editor\6000.6.8f1\Editor\Unity.exe")
SETTINGS=("ProjectSettings/ProjectVersion.txt","ProjectSettings/GraphicsSettings.asset","ProjectSettings/QualitySettings.asset",
          "ProjectSettings/ProjectSettings.asset","Packages/manifest.json","Packages/packages-lock.json")
TEMPLATE="LuoSyntheticGltfMaterialProbe.cs.template"

def sha(p):
    h=hashlib.sha256()
    with p.open("rb") as f:
        for block in iter(lambda:f.read(1024*1024),b""): h.update(block)
    return h.hexdigest()

def check(test,message):
    if not test: raise ValueError(message)

def write(p,obj): p.write_text(json.dumps(obj,indent=2)+"\n",encoding="utf-8")

def main():
    parser=argparse.ArgumentParser(); parser.add_argument("--output",type=Path,required=True); args=parser.parse_args()
    out=args.output.resolve()
    check(out.parent==(ROOT/"Out").resolve() and not out.exists(),"New Out child required")
    check(SANDBOX.resolve()!=ORIGINAL.resolve() and (SANDBOX/".luo-reference-sandbox").read_text().strip()=="LUO_REFERENCE_SANDBOX_V1" and UNITY.is_file(),"Invalid sandbox")
    def sources():
        result={"tool/"+p.name:sha(p) for p in TOOL.iterdir() if p.is_file()}
        for n in SETTINGS:
            h=sha(ORIGINAL/n); check(sha(SANDBOX/n)==h,"Settings mismatch"); result["unity/"+n]=h
        graph_hash=sha(ORIGINAL/GRAPH_REL)
        check(sha(SANDBOX/GRAPH_REL)==graph_hash,"Generic shader graph mismatch")
        result["generic-shader-graph"]=graph_hash
        return result
    before=sources(); out.mkdir()
    report={"task":"R-SYNTHETIC-GLTF-MATERIAL-20261220-01","time":datetime.datetime.now().astimezone().isoformat(),"sources":before}
    def save(): write(out/"batch.json",report)
    graph=audit(ORIGINAL/GRAPH_REL)
    check(graph["sha256"]==before["generic-shader-graph"],"Graph changed")
    report["graph"]=graph
    save()
    installed=SANDBOX/"Assets/LuoReferenceTool/Editor/LuoSyntheticGltfMaterialProbe.cs"
    if installed.exists(): check(sha(installed)==sha(TOOL/TEMPLATE),"Unrelated sandbox probe")
    else: shutil.copy2(TOOL/TEMPLATE,installed)
    command=list(map(str,[UNITY,"-batchmode","-quit","-force-d3d11","-projectPath",SANDBOX,"-executeMethod",
                          "LuoSyntheticGltfMaterialProbe.Run","-luoSyntheticOutput",out,"-logFile",out/"unity-editor.log"]))
    startup=None
    if os.name=="nt":
        startup=subprocess.STARTUPINFO(); startup.dwFlags|=subprocess.STARTF_USESHOWWINDOW; startup.wShowWindow=subprocess.SW_HIDE
    with (out/"unity.log").open("wb") as log:
        p=subprocess.run(command,cwd=ROOT,stdout=log,stderr=subprocess.STDOUT,startupinfo=startup)
    after=sources(); report["command"]=command; report["exitCode"]=p.returncode; report["sourcesUnchanged"]=before==after; save()
    check(p.returncode==0 and before==after,"Unity failed or sources changed")
    samples=json.loads((out/"samples.json").read_text(encoding="utf-8-sig")); rows=samples["samples"]
    check(len(rows)==18 and len({(r["shader"],r["test"]) for r in rows})==18,"Incomplete samples")
    check(all(math.isfinite(v) for r in rows for v in r["rgba"]) and any(r["rgba"][0]>.01 for r in rows),"Invalid GPU samples")
    lookup={(r["shader"],r["test"]):r["rgba"] for r in rows}
    target=lookup[("GLTFUtility/URP/Standard (Metallic)","map-mixed")][0]
    raw=lookup[("Universal Render Pipeline/Lit","map-mixed")][0]
    packed=lookup[("Universal Render Pipeline/Lit","map-packed")][0]
    check(abs(packed-target)<abs(raw-target),"Packed sample did not improve response")
    report["mixedSampleRedError"]={"unconverted":abs(raw-target),"converted":abs(packed-target)}
    shader=samples["gltfShaderPath"]; shader_hash=samples["gltfShaderSha256"]
    if shader.startswith("Assets/"):
        check(shader_hash and sha(ORIGINAL/shader)==sha(SANDBOX/shader)==shader_hash,"Generic shader source mismatch")
    report.update(result="passed",samplesSha256=sha(out/"samples.json"),genericShaderSha256=shader_hash)
    save(); print("Synthetic material samples passed.")

if __name__=="__main__":
    try: main()
    except (ValueError,OSError,KeyError,subprocess.SubprocessError) as e: print("Synthetic probe stopped:",e,file=sys.stderr); sys.exit(1)
