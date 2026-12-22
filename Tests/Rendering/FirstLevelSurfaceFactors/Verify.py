"""Verify first-level scalar evidence against its frozen sources."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

ROOT=Path(__file__).resolve().parents[3]
SANDBOX=ROOT/"Out/UnityReferenceSandbox-20261220-r01"
ORIGINAL=Path(r"D:\Unity\LUO")
BASE=ROOT/"Out/FirstLevelReference-20261220-r05"

def sha(p):
    h=hashlib.sha256()
    with p.open("rb") as f:
        for b in iter(lambda:f.read(1024*1024),b""): h.update(b)
    return h.hexdigest()
def load(p): return json.loads(p.read_text(encoding="utf-8-sig"))
def check(ok,msg):
    if not ok: raise ValueError(msg)

def main():
    p=argparse.ArgumentParser();p.add_argument("--batch",required=True,type=Path);p.add_argument("--check-current",action="store_true");a=p.parse_args()
    out=a.batch.resolve(); b=load(out/"batch.json"); sources=load(out/"sources.json")
    check(b["result"]=="passed" and b["exitCode"]==0 and not b["changedSources"],"Batch outcome")
    check(sha(out/"sources.json")==b["sourceManifestSha256"] and sha(out/"materials.json")==b["materialsSha256"],"Archive hashes")
    if a.check_current:
        for name,h in sources.items():
            if name!="unity-dependency-aggregate": check(sha(Path(name))==h,"Source changed")
        aggregate=hashlib.sha256()
        for item in load(BASE/"unity-info.json")["assets"]:
            for suffix,key in (("","sha256"),(".meta","metaSha256")):
                h=item[key]
                if not h: continue
                for root in (ORIGINAL,SANDBOX): check(sha(root/(item["path"]+suffix))==h,"Scene dependency changed")
                aggregate.update(h.encode("ascii"))
        check(aggregate.hexdigest()==sources["unity-dependency-aggregate"],"Dependency aggregate")
    objects=load(out/"materials.json")["objects"]
    check(len(objects)==9 and all(len(o["surfaces"])==1 for o in objects),"Surface count")
    for obj in objects:
        s=obj["surfaces"][0]
        if s["shaderFamily"]=="GLTF-Standard": check(s["hasRoughness"] and not s["hasSmoothness"] and s["roughness"]==1 and s["metallic"]==1,"GLTF factors")
        elif s["shaderFamily"]=="URP-Lit": check(s["hasSmoothness"] and s["smoothness"]==.5,"URP factors")
        else: raise ValueError("Unexpected shader family")
    print("Nine static surface factors verified.")

if __name__=="__main__":
    try: main()
    except (ValueError,OSError,KeyError) as e: print("Verification failed:",e,file=sys.stderr);sys.exit(1)
