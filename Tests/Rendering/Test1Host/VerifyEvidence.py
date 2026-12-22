"""Verify the saved Test1 rendering evidence and its source snapshots."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

ROOT=Path(__file__).resolve().parents[3]
sys.path.insert(0,str(ROOT/"Tests/Rendering/Capture"))
from CompareCaptures import read_rgb,compare

DEFAULT=ROOT/"Tests/Rendering/Captures/Test1Integrated-2026-12-20-r01"


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def crop(rgb,x0,y0,x1,y1):
    return b"".join(rgb[(y*960+x0)*3:(y*960+x1)*3] for y in range(y0,y1))


def measure(folder):
    ref=read_rgb(folder/"unity-reference.png",960,540)
    result={}
    for name in ("static-before","static-ibl","static-final"):
        candidate=read_rgb(folder/(name+".png"),960,540)
        result[name]={
            "whole":compare(ref,candidate,13)[0],
            "lightPlaneRegion":compare(crop(ref,175,8,223,50),crop(candidate,175,8,223,50),13)[0]}
    if not result["static-final"]["whole"]["meanAbsSrgb"] < result["static-before"]["whole"]["meanAbsSrgb"]:
        raise ValueError("Final image did not improve")
    if not result["static-final"]["lightPlaneRegion"]["meanAbsSrgb"] < result["static-ibl"]["lightPlaneRegion"]["meanAbsSrgb"]:
        raise ValueError("Direct-light correction did not improve the plane")
    static=read_rgb(folder/"static-final.png",960,540)
    video=read_rgb(folder/"video-final.png",960,540)
    result["videoVsStatic"]=compare(static,video,13)[0]
    return result


def check_sources(folder):
    source=folder/"SourceSnapshots"
    scene=json.loads((source/"Games/LUO/Diagnostics/Test1/scene.json").read_text(encoding="utf-8"))
    level=json.loads((source/"Games/LUO/Diagnostics/Test1/level.json").read_text(encoding="utf-8"))
    color=scene["light"]["colorLinear"]
    if any(abs(level["lightColor"][a]-color[b])>1e-8 for a,b in zip("xyz","rgb")):
        raise ValueError("Light color mapping differs")
    if level["objects"][0]["properties"].get("transparentBlend")!="premultipliedSpecular":
        raise ValueError("Missing transparent blend")
    text=json.loads((folder/"unity-text.json").read_text(encoding="utf-8"))
    if not text["rendererMeshMatches"] or not text["cameraOrthographic"] or text["viewportMax"]["z"]>=text["cameraNear"]:
        raise ValueError("Text visibility evidence changed")
    m=text["localToWorld"]
    for vertex in text["vertices"]:
        p=[vertex["position"][a] for a in "xyz"]+[1]
        q=[sum(m[4*r+c]*p[c] for c in range(4)) for r in range(3)]
        if any(q[i]<text["worldMin"][a]-.001 or q[i]>text["worldMax"][a]+.001 for i,a in enumerate("xyz")):
            raise ValueError("Text world bounds differ")
    mutations=json.loads((folder/"shader-mutations.json").read_text(encoding="utf-8"))
    if len(mutations)!=3 or any(m["exitCode"]==0 for m in mutations):
        raise ValueError("Mutation checks missing")
    statuses=json.loads((folder/"checks.json").read_text(encoding="utf-8"))
    if any(statuses.values()): raise ValueError("A final check failed")


def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("--evidence",type=Path,default=DEFAULT)
    p.add_argument("--record",action="store_true",help="Create a new evidence manifest")
    args=p.parse_args();folder=args.evidence
    check_sources(folder)
    files={p.relative_to(folder).as_posix():sha(p) for p in sorted(folder.rglob("*"))
           if p.is_file() and p.name not in ("evidence.json","README.md")}
    result={"formatVersion":1,"width":960,"height":540,"thresholdPerChannel8bit":13,
            "measurements":measure(folder),"files":files}
    manifest=folder/"evidence.json"
    if args.record:
        with manifest.open("x",encoding="utf-8",newline="\n") as f:
            json.dump(result,f,indent=2,ensure_ascii=False);f.write("\n")
    elif json.loads(manifest.read_text(encoding="utf-8"))!=result:
        raise ValueError("Evidence differs from the saved manifest")
    print("Test1 rendering evidence", "recorded" if args.record else "verified")


if __name__=="__main__":
    main()
