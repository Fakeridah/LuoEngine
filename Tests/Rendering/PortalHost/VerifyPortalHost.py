"""Verify PortalHost image hashes, source snapshots and reported image errors."""
import argparse
import hashlib
import json
from pathlib import Path, PurePosixPath
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "Capture"))
from CompareCaptures import read_rgb

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def safe_relative(name):
    p = PurePosixPath(name)
    if p.is_absolute() or ".." in p.parts or chr(92) in name or ":" in name:
        raise ValueError("Unsafe source path " + name)
    return Path(*p.parts)

def mae(a, b):
    if len(a) != len(b):
        raise ValueError("Image lengths differ")
    return sum(abs(x-y) for x,y in zip(a,b)) / (len(a)*255)

def main():
    p=argparse.ArgumentParser()
    p.add_argument("--capture", type=Path, required=True)
    p.add_argument("--source-root", type=Path, required=True)
    p.add_argument("--strict", action="store_true")
    a=p.parse_args()
    d=json.loads((a.capture/"diagnostics.json").read_text(encoding="utf-8-sig"))
    for name, digest in d["sources"].items():
        if sha(a.source_root/safe_relative(name)) != digest:
            raise ValueError("Source hash mismatch " + name)
    for name, digest in d["images"].items():
        if Path(name).name != name or sha(a.capture/name) != digest:
            raise ValueError("Image hash mismatch " + name)
    results=d["results"]
    expected={(w,h,t) for w,h in ((960,540),(800,600),(900,900))
              for t in ("luo.portal.11","luo.portal.12")}
    if {(r["width"],r["height"],r["target"]) for r in results} != expected or len(results)!=len(expected):
        raise ValueError("Missing or duplicate view results")
    if bool(d["allMatched"]) != all(r["matched"] for r in results):
        raise ValueError("Inconsistent strict result")
    for r in results:
        if bool(r["matched"]) != (r["match"] and r["maxDifference"]<=1):
            raise ValueError("Inconsistent view result")
        w,h=r["width"],r["height"]
        if r["target"]!="luo.portal.11" or w==960:
            continue
        imgs={k:read_rgb(a.capture/f"{w}x{h}-{k}.png",w,h)
              for k in ("actual","corrected","reference")}
        for field, name in (("actualMae","actual"),("correctedMae","corrected")):
            if abs(mae(imgs[name],imgs["reference"])-r[field])>1e-12:
                raise ValueError("MAE mismatch " + field)
    print(f"Verified {len(d['sources'])} source hashes, {len(d['images'])} images and {len(results)} view results.")
    if a.strict and not d["allMatched"]:
        print("Shared contract and host mapping are not fully enabled.",file=sys.stderr)
        return 3
    return 0

if __name__=="__main__":
    try:
        sys.exit(main())
    except (OSError,ValueError,KeyError) as e:
        print(e,file=sys.stderr)
        sys.exit(1)
