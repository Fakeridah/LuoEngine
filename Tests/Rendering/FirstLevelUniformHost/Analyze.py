"""Locate residual pixel differences in the uniform-material comparison."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

ROOT=Path(__file__).resolve().parents[3]
BASE=ROOT/"Out/FirstLevelReference-20261220-r05"

def sha(p): return hashlib.sha256(p.read_bytes()).hexdigest()
def main():
    p=argparse.ArgumentParser(); p.add_argument("--batch",type=Path,required=True); a=p.parse_args()
    out=a.batch.resolve(); report=json.loads((out/"batch.json").read_text(encoding="utf-8-sig"))
    if (out/"residual.json").exists(): raise ValueError("Residual report already exists")
    for name in ("native-uniform.png","unity-uniform.png"):
        if sha(out/name)!=report["artifacts"][name]: raise ValueError("Image hash mismatch")
    sys.path.insert(0,str(BASE/"stage/Tests/Rendering/Capture")); from CompareCaptures import read_rgb
    x,y=(read_rgb(out/n,640,360) for n in ("native-uniform.png","unity-uniform.png"))
    active={i for i in range(640*360) if max(abs(x[3*i+c]-y[3*i+c]) for c in range(3))>8}
    total=len(active); components=[]
    while active:
        first=active.pop(); queue=[first]; component=[]
        while queue:
            index=queue.pop(); component.append(index); px=index%640; py=index//640
            for dy in (-1,0,1):
                for dx in (-1,0,1):
                    nx,ny=px+dx,py+dy
                    if 0<=nx<640 and 0<=ny<360:
                        nxt=ny*640+nx
                        if nxt in active: active.remove(nxt); queue.append(nxt)
        xs=[i%640 for i in component]; ys=[i//640 for i in component]
        components.append({"pixels":len(component),"bounds":[min(xs),min(ys),max(xs),max(ys)]})
    components.sort(key=lambda x:(-x["pixels"],x["bounds"]))
    if total!=report["metrics"]["uniform"]["pixelsOver8"]: raise ValueError("Residual count mismatch")
    data={"batchSha256":sha(out/"batch.json"),"analyzerSha256":sha(Path(__file__)),"threshold":8,
          "pixelsOver8":total,"connectedComponents8":len(components),"largestComponents":components[:20]}
    (out/"residual.json").write_text(json.dumps(data,indent=2)+"\n",encoding="utf-8")
    print(json.dumps(data))
if __name__=="__main__":
    try: main()
    except (ValueError,OSError,KeyError) as e: print(e,file=sys.stderr); sys.exit(1)
