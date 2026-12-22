"""Verify the frozen uniform-material comparison without starting an editor."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

ROOT=Path(__file__).resolve().parents[3]
BASE=ROOT/"Out/FirstLevelReference-20261220-r05"
TOOL=Path(__file__).resolve().parent
SANDBOX=ROOT/"Out/UnityReferenceSandbox-20261220-r01"
ORIGINAL=Path(r"D:\Unity\LUO")

def sha(p):
    h=hashlib.sha256()
    with p.open("rb") as f:
        for block in iter(lambda:f.read(1024*1024),b""): h.update(block)
    return h.hexdigest()

def load(p): return json.loads(p.read_text(encoding="utf-8-sig"))
def check(ok,msg):
    if not ok: raise ValueError(msg)

def measure(a,b):
    check(len(a)==len(b)==640*360*3,"Image dimensions")
    return {"meanAbsoluteRgb":[sum(abs(a[i+j]-b[i+j]) for i in range(0,len(a),3))/(640*360) for j in range(3)],
            "pixelsOver8":sum(max(abs(a[i+j]-b[i+j]) for j in range(3))>8 for i in range(0,len(a),3))}

def main():
    p=argparse.ArgumentParser(); p.add_argument("--batch",required=True,type=Path); p.add_argument("--check-current",action="store_true"); a=p.parse_args()
    out=a.batch.resolve(); report=load(out/"batch.json"); sources=load(out/"sources.json"); base=load(BASE/"batch.json")
    check(report["result"]=="passed" and sha(out/"sources.json")==report["sourceManifestSha256"],"Batch manifest")
    check([c["exitCode"] for c in report["commands"]]==[0,0,0] and all(not c["changedSources"] for c in report["commands"]),"Command outcomes")
    for name,h in report["artifacts"].items(): check(sha(out/name)==h,"Artifact hash: "+name)
    for name,h in sources.items():
        if name.startswith("frozen/"): check(sha(BASE/"stage"/name.removeprefix("frozen/"))==h,"Frozen source")
        elif name.startswith("binary/"): check(sha(BASE/"bin"/name.removeprefix("binary/"))==h,"Native binary")
        elif name.startswith("tool/") and a.check_current: check(sha(TOOL/name.removeprefix("tool/"))==h,"Tool changed")
        elif name.startswith("unity-setting/") and a.check_current:
            for root in (ORIGINAL,SANDBOX): check(sha(root/name.removeprefix("unity-setting/"))==h,"Unity settings changed")
    if a.check_current:
        aggregate=hashlib.sha256()
        for item in load(BASE/"unity-info.json")["assets"]:
            for suffix,key in (("","sha256"),(".meta","metaSha256")):
                h=item[key]
                if not h: continue
                for root in (ORIGINAL,SANDBOX): check(sha(root/(item["path"]+suffix))==h,"Unity dependency changed")
                aggregate.update(h.encode("ascii"))
        check(aggregate.hexdigest()==sources["unity-dependency-aggregate"],"Unity aggregate")
        check(sha(SANDBOX/"Assets/LuoReferenceTool/Editor/LuoReferenceCapture.cs")==sources["unity-helper"],"Unity helper changed")
        for template,installed in (("LuoFirstLevelUniformCapture.cs.template","LuoFirstLevelUniformCapture.cs"),("UniformReadColor.shader.template","UniformReadColor.shader")):
            check(sha(SANDBOX/"Assets/LuoReferenceTool/Editor"/installed)==sources["tool/"+template],"Installed probe changed")
    sys.path.insert(0,str(BASE/"stage/Tests/Rendering/Capture")); from CompareCaptures import read_rgb
    def img(p): return read_rgb(p,640,360)
    check(img(out/"native-baseline.png")==img(BASE/"native.png") and img(out/"unity-baseline.png")==img(BASE/"unity.png"),"Baseline changed")
    for label,kind in (("baseline","baseline"),("uniform","uniform")):
        check(measure(img(out/("native-"+kind+".png")),img(out/("unity-"+kind+".png")))==report["metrics"][label],"Pixel metrics")
    pose=load(out/"pose.json"); color=load(out/"unity-info.json")
    check(pose["repeatPixelsOver8"]==pose["restoredPixelsOver8"]==0 and pose["objectCount"]==color["objectCount"]==color["rendererCount"]==9,"Scene or repeat mismatch")
    check(all(abs(c-.21404114)<.0001 for c in color["gpuColor"][:3]),"GPU color mismatch")
    print(json.dumps(report["metrics"])); print("Uniform comparison verification passed.")

if __name__=="__main__":
    try: main()
    except (ValueError,OSError,KeyError) as e:
        print("Verification failed:",e,file=sys.stderr); sys.exit(1)
