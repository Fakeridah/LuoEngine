"""Verify frozen static-surface comparison, without launching Unity or the engine."""
import argparse
import hashlib
import json
from pathlib import Path
import sys
from Run import ROOT,TOOL,BASE,STAGE,SANDBOX,ORIGINAL,GRAPH,sha,load,check,png_size,metrics

def main():
    p=argparse.ArgumentParser();p.add_argument("--batch",required=True,type=Path);p.add_argument("--check-current",action="store_true");a=p.parse_args()
    out=a.batch.resolve(); b=load(out/"batch.json"); src=load(out/"sources.json")
    check(b["result"]=="passed" and sha(out/"sources.json")==b["sourceManifestSha256"],"Batch manifest")
    check(all(c["exitCode"]==0 and not c["changedSources"] for c in b["commands"]),"Commands")
    for n,h in b["mapsSha256"].items():
        check(sha(out/"maps"/n)==h,"Map hash")
        if n.endswith(".png"): check(all(0<v<=8192 for v in png_size(out/"maps"/n)),"Map dimensions")
    for n,h in b["artifacts"].items(): check(sha(out/n)==h,"Artifact hash")
    for n,h in src.items():
        if n.startswith("frozen/"): check(sha(STAGE/n[7:])==h,"Frozen source")
        elif n.startswith("binary/"): check(sha(BASE/"bin"/n[7:])==h,"Frozen binary")
        elif a.check_current and n.startswith("tool/"): check(sha(TOOL/n[5:])==h,"Tool changed")
        elif a.check_current and n.startswith("unity/"):
            for root in (ORIGINAL,SANDBOX): check(sha(root/n[6:])==h,"Unity setting")
    if a.check_current:
        for root in (ORIGINAL,SANDBOX): check(sha(root/GRAPH)==src["generic-shader-graph"],"Shader graph")
        aggregate=hashlib.sha256()
        for item in load(BASE/"unity-info.json")["assets"]:
            for suffix,key in (("","sha256"),(".meta","metaSha256")):
                h=item[key]
                if not h: continue
                for root in (ORIGINAL,SANDBOX): check(sha(root/(item["path"]+suffix))==h,"Unity dependency")
                aggregate.update(h.encode("ascii"))
        check(aggregate.hexdigest()==src["unity-dependency-aggregate"],"Unity aggregate")
        for template,installed in (("LuoFirstLevelStaticSurfaceBake.cs.template","LuoFirstLevelStaticSurfaceBake.cs"),("StaticSurfaceBake.shader.template","StaticSurfaceBake.shader")):
            check(sha(SANDBOX/"Assets/LuoReferenceTool/Editor"/installed)==src["tool/"+template],"Installed probe")
    sys.path.insert(0,str(STAGE/"Tests/Rendering/Capture"));from CompareCaptures import read_rgb
    def image(p): return read_rgb(p,640,360)
    reference=image(BASE/"unity.png")
    check(image(out/"native-baseline.png")==image(BASE/"native.png"),"Baseline")
    for mode,m in b["metrics"].items():
        name={"baseline":"native-baseline.png","converted":"native-converted.png"}.get(mode,"variants/"+mode+".png")
        check(metrics(image(out/name),reference)==m,"Pixel metric: "+mode)
    pose=load(out/"pose.json");check(pose["repeatPixelsOver8"]==pose["restoredPixelsOver8"]==0,"Repeat")
    maps=load(out/"maps/maps.json");check(len(maps["surfaces"])==9,"Surface count")
    if "tangents" in maps:
        check(len(maps["tangents"])==9 and all(abs(t["tangentDotMean"]-1)<1e-4 and abs(t["bitangentDotMean"]+1)<1e-4 for t in maps["tangents"]),"Tangent basis")
    print("Static surface verification passed.");print(json.dumps(b["metrics"]["converted"]))
if __name__=="__main__":
    try: main()
    except (ValueError,OSError,KeyError) as e: print("Verification failed:",e,file=sys.stderr);sys.exit(1)
