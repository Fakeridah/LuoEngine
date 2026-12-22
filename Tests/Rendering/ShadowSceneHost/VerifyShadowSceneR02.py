"""Verify fixed-scene shadow evidence and current source inputs."""
from pathlib import Path
import argparse,hashlib,json,sys
ROOT=Path(__file__).resolve().parents[3]
EV=Path(__file__).resolve().parent/"Evidence-2026-12-20-r02"
sys.path.insert(0,str(ROOT/"Tests/Rendering/Capture"))
from CompareCaptures import read_rgb
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def read(p):return json.loads(p.read_text(encoding="utf-8-sig"))
def changed(a,b,tolerance):
    return sum(max(abs(a[i+j]-b[i+j]) for j in range(3))>tolerance for i in range(0,len(a),3))
def main():
    p=argparse.ArgumentParser();p.add_argument("--check-current",action="store_true");args=p.parse_args()
    manifest=read(EV/"manifest.json")
    for name,digest in manifest["files"].items():
        if sha(EV/name)!=digest:raise ValueError("Evidence changed: "+name)
    for name,digest in manifest["testInputs"].items():
        if args.check_current and sha(ROOT/name)!=digest:raise ValueError("Test input changed: "+name)
    run=read(EV/"run.json");result=read(EV/"results.json")
    if sha(EV/"source-manifest.json")!=run["sourceManifestSha256"] or sha(EV/"probe.cs.txt")!=run["probeSha256"]:
        raise ValueError("Source or probe mismatch")
    sources=read(EV/"source-manifest.json")["files"]
    for name,digest in manifest["currentInputs"].items():
        if sources.get(name)!=digest:raise ValueError("Source manifest mismatch: "+name)
        if args.check_current and sha(ROOT/name)!=digest:raise ValueError("Current source changed: "+name)
    if result["portalViews"]<2 or result["portalSharedFlags"]<=0:raise ValueError("Portal checks missing")
    if len(result["scenes"])!=6:raise ValueError("Expected six views")
    for scene in "ABC":
        off=read_rgb(EV/"images"/f"Test_{scene}-off.png",960,540)
        on=read_rgb(EV/"images"/f"Test_{scene}-on.png",960,540)
        row=next(r for r in result["scenes"] if r["scene"]==f"Test_{scene}" and r["view"]=="spawn")
        if changed(off,on,8)!=row["shadowPixelsOver8"]:raise ValueError("Shadow image metrics changed")
    for row in result["scenes"]:
        if any(row[n] for n in ("offResolutionPixelsOver1","mirrorPixelsOver1","repeatPixelsOver1")):
            raise ValueError("Shadow stability check failed")
    print("Shadow scene evidence verified.")
if __name__=="__main__":main()
