"""Verify material anisotropy GPU evidence and optionally current input hashes."""
import argparse
import hashlib
import json
import math
from pathlib import Path
import sys
ROOT=Path(__file__).resolve().parents[3]
sys.path.insert(0,str(ROOT/"Tests/Rendering/Capture"))
import CompareCaptures as cc

def sha(p): return hashlib.sha256(p.read_bytes()).hexdigest()
def read(p): return json.loads(p.read_text(encoding="utf-8-sig"))
def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("evidence",type=Path)
    p.add_argument("--check-current",action="store_true")
    a=p.parse_args();root=a.evidence
    manifest=read(root/"manifest.json");results=read(root/"images/results.json")
    for name,digest in manifest["artifacts"].items():
        if sha(root/name)!=digest: raise ValueError("Artifact changed "+name)
    if a.check_current:
        for name,digest in manifest["inputs"].items():
            if sha(ROOT/name)!=digest: raise ValueError("Input changed "+name)
    if not results["defaultAndRestoreMatch"] or not results["invalidRejected"]:
        raise ValueError("GPU state checks failed")
    linear=cc.read_rgb(root/"images/linear.png",256,256)
    for level,key in ((4,"linearVs4"),(16,"linearVs16")):
        other=cc.read_rgb(root/("images/anisotropy-"+str(level)+".png"),256,256)
        metrics,_=cc.compare(linear,other,8);expected=results[key]
        if (metrics["pixelsOverThreshold"]!=expected["pixelsOver8"] or
            metrics["maxChannelDifference"]!=expected["maxChannelDifference"] or
            not math.isclose(metrics["meanAbsSrgb"],expected["meanAbsSrgb"],abs_tol=1e-12) or
            metrics["pixelsOverThreshold"]<=100):
            raise ValueError("GPU metric mismatch "+key)
    print("Material anisotropy evidence verified.")
if __name__=="__main__":
    try: main()
    except (OSError,ValueError,KeyError) as e: raise SystemExit(str(e))
