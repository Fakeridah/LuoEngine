"""Verify the four rendering checks against the same preview source snapshot."""
from pathlib import Path
import argparse, hashlib, json, sys
ROOT=Path(__file__).resolve().parents[3]
BASE=Path(__file__).resolve().parent
EV=BASE/"Evidence-2026-12-20-r02"
sys.path.insert(0,str(ROOT/"Tests/Rendering/Capture"))
from CompareCaptures import read_rgb

def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def read(p):return json.loads(p.read_text(encoding="utf-8-sig"))
def diff(a,b,t):
    return sum(max(abs(a[i+j]-b[i+j]) for j in range(3))>t for i in range(0,len(a),3))
def count(data,red):
    result=0
    for i in range(0,len(data),3):
        a,b=(data[i],data[i+1]) if red else (data[i+1],data[i])
        result+=a>100 and a>b*2 and a>data[i+2]*2
    return result

def main():
    p=argparse.ArgumentParser();p.add_argument("--check-current",action="store_true");args=p.parse_args()
    m=read(EV/"manifest.json")
    for n,h in m["files"].items():
        if sha(EV/n)!=h:raise ValueError("Evidence changed: "+n)
    source=read(EV/"source-manifest.json")["files"]
    for n,h in m["renderInputs"].items():
        if source.get(n)!=h:raise ValueError("Snapshot mismatch: "+n)
        if args.check_current and sha(ROOT/n)!=h:raise ValueError("Current rendering input changed: "+n)
    for n,h in m["testInputs"].items():
        if args.check_current and sha(ROOT/n)!=h:raise ValueError("Test input changed: "+n)
    for name in ("shadow","portal","camera","first-level"):
        folder=EV/name;run=read(folder/"run.json")
        if sha(EV/"source-manifest.json")!=run["sourceManifestSha256"] or sha(folder/"probe.cs.txt")!=run["probeSha256"]:
            raise ValueError("Run provenance mismatch: "+name)
        if run["captureNativeSha256"]!=m["captureNativeSha256"]:raise ValueError("Capture binary mismatch: "+name)
    shadow=read(EV/"shadow/results.json")
    if len(shadow["scenes"])!=6 or shadow["portalViews"]<6 or shadow["portalSharedFlags"]<1:
        raise ValueError("Missing shadow views")
    for row in shadow["scenes"]:
        if any(row[k] for k in ("offResolutionPixelsOver1","mirrorPixelsOver1","repeatPixelsOver1")):
            raise ValueError("Unstable shadow view")
    for scene in "ABC":
        a=read_rgb(EV/f"shadow/images/Test_{scene}-off.png",960,540)
        b=read_rgb(EV/f"shadow/images/Test_{scene}-on.png",960,540)
        row=next(r for r in shadow["scenes"] if r["scene"]==f"Test_{scene}" and r["view"]=="spawn")
        if diff(a,b,8)!=row["shadowPixelsOver8"]:raise ValueError("Shadow metric mismatch")
    portal=read(EV/"portal/results.json")
    if len(portal["results"])!=12 or portal["visibleCases"]!=8:raise ValueError("Missing portal poses")
    for row in portal["results"]:
        a=read_rgb(EV/"portal/images"/row["image"],640,360)
        if row["repeatPixelsOver1"] or row["viewsRead"]!=6:raise ValueError("Unstable portal view")
        if row["hiddenImage"]:
            b=read_rgb(EV/"portal/images"/row["hiddenImage"],640,360)
            if diff(a,b,8)!=row["portalPixelsOver8"]:raise ValueError("Portal metric mismatch")
    camera=read(EV/"camera/results.json")
    if (camera["near"],camera["portalNear"],camera["far"],camera["fov"],camera["propagated"])!=(.01,.01905,1000,73.73979,12):
        raise ValueError("Unexpected camera settings")
    for name,value in camera["metrics"].items():
        image="plane-on" if name.startswith("plane-") else name
        size=(180,180) if name.startswith("square-") else (320,180)
        if count(read_rgb(EV/"camera/images"/(image+".png"),*size),name!="plane-green")!=value:
            raise ValueError("Camera metric mismatch: "+name)
    first=read(EV/"first-level/results.json")
    a=read_rgb(EV/"first-level/images/first-level.png",640,360)
    b=read_rgb(EV/"first-level/images/geometry-hidden.png",640,360)
    if first["level"]!="luo.first-level" or first["repeatPixelsOver1"] or diff(a,b,8)!=first["geometryPixelsOver8"]:
        raise ValueError("First-level metric mismatch")
    print("Preview rendering evidence verified.")
if __name__=="__main__":main()
