"""Verify archived synthetic GPU samples and the generic shader graph."""
import argparse
import hashlib
import json
import math
from pathlib import Path
import sys
from GraphAudit import GRAPH_REL,audit
from PackMaps import pack_metal_rough,pack_occlusion

ROOT=Path(__file__).resolve().parents[3]
TOOL=Path(__file__).resolve().parent
ORIGINAL=Path(r"D:\Unity\LUO")
SANDBOX=ROOT/"Out/UnityReferenceSandbox-20261220-r01"

def sha(p): return hashlib.sha256(p.read_bytes()).hexdigest()
def load(p): return json.loads(p.read_text(encoding="utf-8-sig"))
def check(ok,msg):
    if not ok: raise ValueError(msg)

def main():
    p=argparse.ArgumentParser();p.add_argument("--batch",type=Path,required=True);p.add_argument("--check-current",action="store_true");a=p.parse_args()
    out=a.batch.resolve(); b=load(out/"batch.json")
    check(b["result"]=="passed" and b["exitCode"]==0 and b["sourcesUnchanged"],"Batch outcome")
    check(sha(out/"samples.json")==b["samplesSha256"],"Sample hash")
    check(audit(ORIGINAL/GRAPH_REL)==b["graph"] and audit(SANDBOX/GRAPH_REL)==b["graph"],"Shader graph")
    if a.check_current:
        for name,h in b["sources"].items():
            if name.startswith("tool/"): check(sha(TOOL/name[5:])==h,"Tool changed")
            elif name.startswith("unity/"):
                for root in (ORIGINAL,SANDBOX): check(sha(root/name[6:])==h,"Settings changed")
        check(sha(SANDBOX/"Assets/LuoReferenceTool/Editor/LuoSyntheticGltfMaterialProbe.cs")==b["sources"]["tool/LuoSyntheticGltfMaterialProbe.cs.template"],"Installed probe changed")
    rows=load(out/"samples.json")["samples"]; check(len(rows)==18,"Sample count")
    check(all(math.isfinite(x) for row in rows for x in row["rgba"]),"Nonfinite sample")
    lookup={(r["shader"],r["test"]):r["rgba"] for r in rows}
    gltf=lookup[("GLTFUtility/URP/Standard (Metallic)","map-mixed")][0]
    raw=lookup[("Universal Render Pipeline/Lit","map-mixed")][0]
    packed=lookup[("Universal Render Pipeline/Lit","map-packed")][0]
    check(abs(raw-gltf)==b["mixedSampleRedError"]["unconverted"] and abs(packed-gltf)==b["mixedSampleRedError"]["converted"] and abs(packed-gltf)<abs(raw-gltf),"Response comparison")
    check(pack_metal_rough(bytes((51,102,204,153)),.5,.5)==bytes((102,0,0,204)),"Packing reference")
    check(pack_occlusion(bytes((17,22,33,44)))==bytes((255,17,255,255)),"Occlusion reference")
    print(json.dumps(b["mixedSampleRedError"]));print("Synthetic material verification passed.")

if __name__=="__main__":
    try: main()
    except (ValueError,OSError,KeyError) as e: print("Verification failed:",e,file=sys.stderr);sys.exit(1)
