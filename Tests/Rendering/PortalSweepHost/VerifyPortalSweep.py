"""Verify the fixed-portal camera sweep and its archived inputs."""
from pathlib import Path
import argparse, hashlib, json, sys

ROOT=Path(__file__).resolve().parents[3]
EV=Path(__file__).resolve().parent/"Evidence-2026-12-20-r01"
sys.path.insert(0,str(ROOT/"Tests/Rendering/Capture"))
from CompareCaptures import read_rgb

def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def read(path):return json.loads(path.read_text(encoding="utf-8-sig"))
def changed(a,b,tolerance):
    return sum(max(abs(a[i+j]-b[i+j]) for j in range(3))>tolerance for i in range(0,len(a),3))

def main():
    parser=argparse.ArgumentParser()
    parser.add_argument("--check-current",action="store_true")
    args=parser.parse_args()
    manifest=read(EV/"manifest.json")
    for name,digest in manifest["files"].items():
        if sha(EV/name)!=digest:raise ValueError("Evidence changed: "+name)
    run=read(EV/"run.json")
    if sha(EV/"source-manifest.json")!=run["sourceManifestSha256"]:
        raise ValueError("Source manifest mismatch")
    if sha(EV/"probe.cs.txt")!=run["probeSha256"]:
        raise ValueError("Probe mismatch")
    sources=read(EV/"source-manifest.json")["files"]
    for name,digest in manifest["currentInputs"].items():
        if sources.get(name)!=digest:raise ValueError("Snapshot mismatch: "+name)
        if args.check_current and sha(ROOT/name)!=digest:raise ValueError("Current input changed: "+name)
    for name,digest in manifest["testInputs"].items():
        if args.check_current and sha(ROOT/name)!=digest:raise ValueError("Test input changed: "+name)
    result=read(EV/"results.json")
    if (result["width"],result["height"],result["viewCount"])!=(640,360,6):
        raise ValueError("Unexpected view configuration")
    rows=result["results"]
    if {(r["portal"],r["pose"]) for r in rows}!={(p,n) for p in (11,12) for n in ("far","mid","near","close","crossed","exit")}:
        raise ValueError("Incomplete sweep")
    for row in rows:
        main=read_rgb(EV/"images"/row["image"],640,360)
        if row["repeatPixelsOver1"] or row["viewsRead"]!=6:raise ValueError("Unstable frame or missing view")
        if row["hiddenImage"]:
            hidden=read_rgb(EV/"images"/row["hiddenImage"],640,360)
            if changed(main,hidden,8)!=row["portalPixelsOver8"] or row["portalPixelsOver8"]<=100:
                raise ValueError("Portal surface metric mismatch")
    print("Portal sweep evidence verified.")

if __name__=="__main__":main()