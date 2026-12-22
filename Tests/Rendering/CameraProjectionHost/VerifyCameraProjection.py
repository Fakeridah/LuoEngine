"""Verify camera projection GPU evidence and its rendering inputs."""
from pathlib import Path
import argparse, hashlib, json, sys

ROOT=Path(__file__).resolve().parents[3]
BASE=Path(__file__).resolve().parent
EV=BASE/"Evidence-2026-12-20-r01"
sys.path.insert(0,str(ROOT/"Tests/Rendering/Capture"))
from CompareCaptures import read_rgb

def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def read(p):return json.loads(p.read_text(encoding="utf-8-sig"))
def count(data,red=True):
    total=0
    for i in range(0,len(data),3):
        a,b=(data[i],data[i+1]) if red else (data[i+1],data[i])
        total+=a>100 and a>b*2 and a>data[i+2]*2
    return total

def main():
    p=argparse.ArgumentParser();p.add_argument("--check-current",action="store_true");args=p.parse_args()
    manifest=read(EV/"manifest.json")
    for name,digest in manifest["files"].items():
        if sha(EV/name)!=digest:raise ValueError("Evidence changed: "+name)
    run=read(EV/"run.json")
    if sha(EV/"source-manifest.json")!=run["sourceManifestSha256"] or sha(EV/"probe.cs.txt")!=run["probeSha256"]:
        raise ValueError("Source or probe mismatch")
    sources=read(EV/"source-manifest.json")["files"]
    for name,digest in manifest["currentInputs"].items():
        if sources.get(name)!=digest:raise ValueError("Snapshot mismatch: "+name)
        if args.check_current and sha(ROOT/name)!=digest:raise ValueError("Current input changed: "+name)
    for name,digest in manifest["testInputs"].items():
        if args.check_current and sha(ROOT/name)!=digest:raise ValueError("Test input changed: "+name)
    result=read(EV/"results.json")
    if (result["near"],result["portalNear"],result["far"],result["fov"],result["propagated"])!=(.01,.01905,1000,73.73979,12):
        raise ValueError("Unexpected camera parameters")
    for name,value in result["metrics"].items():
        image="plane-on" if name.startswith("plane-") else name
        size=(180,180) if name.startswith("square-") else (320,180)
        if count(read_rgb(EV/"images"/(image+".png"),*size),name!="plane-green")!=value:
            raise ValueError("GPU image metric changed: "+name)
    for name in ("near-default","far-inside","fov-inside","square-matched","plane-green"):
        if result["metrics"][name]<=50:raise ValueError("Expected visible: "+name)
    for name in ("near-portal","far-outside","fov-outside","square-own","plane-red"):
        if result["metrics"][name]!=0:raise ValueError("Expected clipped: "+name)
    print("Camera projection evidence verified.")

if __name__=="__main__":main()
