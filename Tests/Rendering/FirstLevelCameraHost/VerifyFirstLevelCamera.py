"""Verify first-level camera captures and their source snapshot."""
from pathlib import Path
import argparse, hashlib, json, sys
ROOT=Path(__file__).resolve().parents[3]
BASE=Path(__file__).resolve().parent
EV=BASE/"Evidence-2026-12-20-r01"
sys.path.insert(0,str(ROOT/"Tests/Rendering/Capture"))
from CompareCaptures import read_rgb

def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def read(p):return json.loads(p.read_text(encoding="utf-8-sig"))
def main():
    parser=argparse.ArgumentParser();parser.add_argument("--check-current",action="store_true");args=parser.parse_args()
    manifest=read(EV/"manifest.json")
    for n,h in manifest["files"].items():
        if sha(EV/n)!=h:raise ValueError("Evidence changed: "+n)
    run=read(EV/"run.json")
    for n,key in (("source-manifest.json","sourceManifestSha256"),("probe.cs.txt","probeSha256"),("capture-cmake-cache.txt","captureCmakeCacheSha256")):
        if sha(EV/n)!=run[key]:raise ValueError("Run input mismatch: "+n)
    sources=read(EV/"source-manifest.json")["files"]
    for n,h in manifest["currentInputs"].items():
        if sources.get(n)!=h:raise ValueError("Snapshot mismatch: "+n)
        if args.check_current and sha(ROOT/n)!=h:raise ValueError("Current input changed: "+n)
    for n,h in manifest["testInputs"].items():
        if args.check_current and sha(ROOT/n)!=h:raise ValueError("Test input changed: "+n)
    r=read(EV/"results.json")
    if (r["level"],r["near"],r["far"],r["fov"],r["repeatPixelsOver1"])!=("luo.first-level",.01,1000,73.73979,0):
        raise ValueError("Unexpected camera result")
    a=read_rgb(EV/"images/first-level.png",640,360); b=read_rgb(EV/"images/geometry-hidden.png",640,360)
    diff=sum(max(abs(a[i+j]-b[i+j]) for j in range(3))>8 for i in range(0,len(a),3))
    if diff!=r["geometryPixelsOver8"] or diff<=1000 or r["objectCount"]<9:raise ValueError("Geometry metric mismatch")
    print("First-level camera evidence verified.")
if __name__=="__main__":main()
