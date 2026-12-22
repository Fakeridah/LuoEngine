"""Verify HUD runtime captures and frozen source hashes."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

sys.path.insert(0,str(Path(__file__).resolve().parents[1]/"Capture"))
from CompareCaptures import read_rgb

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def main():
    parser=argparse.ArgumentParser()
    parser.add_argument("--output",type=Path,required=True)
    parser.add_argument("--source-root",type=Path,required=True)
    args=parser.parse_args()
    out=args.output
    sources=json.loads((out/"sources.json").read_text(encoding="utf-8"))
    for name,digest in sources.items():
        if sha(args.source_root/name)!=digest:
            raise ValueError("Source changed: "+name)
    index=json.loads((out/"capture-index.json").read_text(encoding="utf-8"))
    capture=out/"capture"
    expected={"initial.png","initial-no-text.png","moving.png","moving-no-text.png","previous-text.png","results.json"}
    if set(index)!=expected: raise ValueError("Incomplete capture index")
    for name,digest in index.items():
        if sha(capture/name)!=digest: raise ValueError("Capture changed: "+name)
    result=json.loads((capture/"results.json").read_text(encoding="utf-8"))
    if (result["width"],result["height"],result["ticks"],result["tickSeconds"])!=(800,600,32,1/128):
        raise ValueError("Unexpected scenario")
    if result["initial"]["Time"]==result["moved"]["Time"] or result["initial"]["Speed"]>=result["moved"]["Speed"]:
        raise ValueError("HUD values did not advance")
    if result["repeatPixelsOver1"]!=0: raise ValueError("Unstable scene")
    images={n:read_rgb(capture/(n+".png"),800,600)
            for n in ("initial","initial-no-text","moving","moving-no-text","previous-text")}
    for key,a,b in (("firstDiff","initial","initial-no-text"),
                    ("secondDiff","moving","moving-no-text"),
                    ("transition","moving","previous-text")):
        metrics=result[key]
        boxes=metrics["boxes"]
        if not boxes or any(len(r)!=4 or not (0<=r[0]<r[2]<=800 and 0<=r[1]<r[3]<=600) for r in boxes):
            raise ValueError("Invalid bounds: "+key)
        left,right=images[a],images[b]
        changed=outside=0
        for i in range(0,len(left),3):
            if max(abs(left[i]-right[i]),abs(left[i+1]-right[i+1]),abs(left[i+2]-right[i+2]))<=8:
                continue
            changed+=1
            x=(i//3)%800
            y=(i//3)//800
            if not any(l<=x<r and t<=y<bt for l,t,r,bt in boxes): outside+=1
        if changed<50 or changed!=metrics["changedPixels"] or outside!=0 or outside!=metrics["outsidePixels"]:
            raise ValueError("Pixel comparison failed: "+key)
        print(key,"changed",changed,"outside",outside)
    print("HUD runtime sources and captures verified.")

if __name__=="__main__":
    try: main()
    except (OSError,ValueError,KeyError,TypeError) as e:
        print("HUD runtime verification failed:",e,file=sys.stderr)
        sys.exit(1)
