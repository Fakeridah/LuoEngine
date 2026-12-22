"""Attribute archived first-level screen residuals to approximate static surfaces."""
import argparse
import hashlib
import json
import math
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "Tests/Rendering/Capture"))
from CompareCaptures import read_rgb, write_rgb

STAGE = ROOT / "Out/PublishSource-89009086cf9149468b40d49b004015c6-stage"
PACKAGE = ROOT / "Out/release/LuoEngine-preview-20261221-r32"
RELEASE = ROOT / "Out/RenderingReleaseR32-20261221-r01"
REFERENCE = ROOT / "Out/FirstLevelReference-20261220-r05"
SOURCE_SHA = "4A76882F065D35B98AE7324E11196969BAE06633AEAEC5CA647680C514828D4E"
PACKAGE_SHA = "B060544037B4DE8C445E919330AD4EFB5967371DE9FB7F1A286AAAFA83970A2F"

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()

def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))

def require(ok, message):
    if not ok:
        raise ValueError(message)

def vec(d):
    return (d["x"], d["y"], d["z"])

def sub(a, b):
    return tuple(x-y for x,y in zip(a,b))

def rotate(q, v):
    # Unit quaternion, active rotation of a column vector.
    x,y,z,w = q
    n = math.sqrt(x*x+y*y+z*z+w*w)
    require(n > 0, "Invalid quaternion")
    x,y,z,w = x/n,y/n,z/n,w/n
    a,b,c = v
    tx,ty,tz = 2*(y*c-z*b),2*(z*a-x*c),2*(x*b-y*a)
    return (a+w*tx+y*tz-z*ty, b+w*ty+z*tx-x*tz, c+w*tz+x*ty-y*tx)

def quat(d):
    return (d["x"],d["y"],d["z"],d["w"])

def local_transform(obj):
    q = quat(obj["rotation"])
    inverse = (-q[0],-q[1],-q[2],q[3])
    scale = vec(obj["scale"])
    require(all(s > 0 for s in scale), "Negative or zero scale is unsupported")
    def transform(v):
        return tuple(a/s for a,s in zip(rotate(inverse,v),scale))
    return transform

def hit_cube(origin, direction, near, far):
    entry, exit = -math.inf, math.inf
    for o,d in zip(origin,direction):
        if abs(d) < 1e-12:
            if o < -.5 or o > .5:
                return None
        else:
            a,b = (-.5-o)/d,(.5-o)/d
            entry,exit = max(entry,min(a,b)),min(exit,max(a,b))
    # Back faces are culled. A clipped entry face cannot be replaced by the exit.
    return entry if near <= entry <= far and entry <= exit else None

def hit_plane(origin, direction, near, far):
    # Unity's plane has an upward local normal and a 10 by 10 extent.
    if direction[1] >= -1e-12:
        return None
    t = -origin[1]/direction[1]
    if not near <= t <= far:
        return None
    x,z = origin[0]+t*direction[0],origin[2]+t*direction[2]
    return t if abs(x) <= 5 and abs(z) <= 5 else None

def prepare(objects, pose):
    camera = vec(pose["position"])
    camera_q = quat(pose["rotation"])
    basis = [rotate(camera_q,v) for v in ((1,0,0),(0,1,0),(0,0,1))]
    out = []
    for i,obj in enumerate(objects):
        require(obj["visible"] and obj["mesh"] in ("cube","plane"), "Unsupported geometry")
        material = obj.get("material") or {}
        require(not any(material.get(k,False) for k in ("transparent","alphaClip","doubleSided")),
                "Unsupported material flags")
        transform = local_transform(obj)
        origin = transform(sub(camera,vec(obj["position"])))
        axes = [transform(v) for v in basis]
        out.append((i,obj["mesh"],origin,axes))
    return out

def nearest(prepared, x, y, near, far):
    best, depth = None, math.inf
    for index,mesh,origin,(right,up,forward) in prepared:
        direction = tuple(x*a+y*b+c for a,b,c in zip(right,up,forward))
        t = (hit_cube if mesh == "cube" else hit_plane)(origin,direction,near,far)
        if t is not None and t < depth:
            best,depth = index,t
    return best

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output",type=Path,help="New output directory")
    args=parser.parse_args()
    require(sha(Path(str(STAGE)+".sources.json"))==SOURCE_SHA,"Source manifest changed")
    require(sha(PACKAGE/"package-manifest.json")==PACKAGE_SHA,"Package manifest changed")
    sm=load(Path(str(STAGE)+".sources.json"))["files"]
    pm={f["path"].replace("\\","/"):f["sha256"].upper() for f in load(PACKAGE/"package-manifest.json")["files"]}
    level=PACKAGE/"Games/LUO/Levels/FirstLevel.json"
    camera=STAGE/"Games/LUO/Content/first-level-camera.json"
    require(sha(level)==pm["Games/LUO/Levels/FirstLevel.json"],"Published level changed")
    require(sha(camera)==sm["Games/LUO/Content/first-level-camera.json"].upper(),"Camera source changed")
    pose_path=REFERENCE/"pose.json"
    unity_path=REFERENCE/"unity.png"
    batch=load(REFERENCE/"batch.json")
    require(sha(pose_path)==batch["artifacts"]["pose.json"].upper(),"Reference pose changed")
    require(sha(unity_path)==batch["artifacts"]["unity.png"].upper(),"Unity reference changed")
    require(sha(RELEASE/"manifest.json")=="E52B6FC7C31A0DB43E567E31F2D3F4C7292258559571C835E925EC93750AC6F6",
            "Release evidence manifest changed")
    manifest=load(RELEASE/"manifest.json")["files"]
    runtime_path=RELEASE/"first-level/capture/results.json"
    require(sha(runtime_path)==manifest[runtime_path.relative_to(ROOT).as_posix()].upper(),
            "Runtime camera report changed")
    rgba_path=RELEASE/"first-level/capture/first-level.rgba"
    require(sha(rgba_path)==manifest[rgba_path.relative_to(ROOT).as_posix()].upper(),"Capture changed")
    pose=load(pose_path)
    cfg=load(camera)
    require(abs(cfg["verticalFov"]-pose["verticalFov"])<1e-5 and
            cfg["initialViewEulerDegrees"]=={"x":0.0,"y":90.0,"z":0.0},
            "Reference camera configuration changed")
    # Compare the runtime capture's position and field of view with the reference.
    expected_forward=rotate(quat(pose["rotation"]),(0,0,1))
    require(all(abs(a-b)<1e-5 for a,b in zip(expected_forward,(1,0,0))),"Reference rotation differs")
    runtime=load(runtime_path)["camera"]
    require(all(abs(runtime[k.upper()]-pose["position"][k])<1e-4 for k in ("x","y","z"))
            and abs(runtime["VerticalFov"]-pose["verticalFov"])<1e-4,"Capture camera differs")
    w,h=pose["width"],pose["height"]
    require((w,h)==(640,360),"Unexpected reference size")
    rgba=rgba_path.read_bytes()
    require(len(rgba)==w*h*4,"Unexpected RGBA size")
    unity=read_rgb(unity_path,w,h)
    prepared=prepare(load(level)["objects"],pose)
    f=1/math.tan(math.radians(pose["verticalFov"])/2)
    fx=f*h/w
    stats={i:dict(pixels=0,over8=0,over32=0,maxChannelDifference=0,totalMaxDifference=0)
           for i in [None]+list(range(len(prepared)))}
    palette=[(230,75,60),(65,150,235),(75,190,100),(240,185,60),(185,90,210),
             (50,205,190),(240,130,65),(125,125,240),(200,200,200)]
    mask=bytearray(w*h*3)
    labels=bytearray(w*h)
    differences=bytearray(w*h)
    for y in range(h):
        cy=(1-2*(y+.5)/h)/f
        for x in range(w):
            cx=(2*(x+.5)/w-1)/fx
            index=nearest(prepared,cx,cy,pose["near"],pose["far"])
            i=y*w+x
            d=max(abs(rgba[4*i+c]-unity[3*i+c]) for c in range(3))
            labels[i]=255 if index is None else index
            differences[i]=d
            s=stats[index]
            s["pixels"]+=1
            s["over8"]+=d>8
            s["over32"]+=d>32
            s["maxChannelDifference"]=max(s["maxChannelDifference"],d)
            s["totalMaxDifference"]+=d
            color=(0,0,0) if index is None else palette[index]
            mask[3*i:3*i+3]=bytes(color)
    require(sum(s["over8"] for s in stats.values())==15758,"Residual count changed")
    for s in stats.values():
        total=s.pop("totalMaxDifference")
        s["meanMaxDifference"]=total/s["pixels"] if s["pixels"] else 0
        s["over8OnBoundary"]=0
        s["over8BoundsInclusive"]=None
    for i,d in enumerate(differences):
        if d<=8:
            continue
        x,y=i%w,i//w
        label=labels[i]
        s=stats[None if label==255 else label]
        bounds=s["over8BoundsInclusive"]
        s["over8BoundsInclusive"]=[x,y,x,y] if bounds is None else [
            min(bounds[0],x),min(bounds[1],y),max(bounds[2],x),max(bounds[3],y)]
        if any(labels[ny*w+nx]!=label for ny in range(max(0,y-1),min(h,y+2))
               for nx in range(max(0,x-1),min(w,x+2))):
            s["over8OnBoundary"]+=1
    report=dict(scope="Approximate CPU pixel-center visibility of published static cube and plane surfaces",
                sourceManifestSha256=SOURCE_SHA,packageManifestSha256=PACKAGE_SHA,
                inputs={p.relative_to(ROOT).as_posix():sha(p) for p in (level,camera,pose_path,unity_path,rgba_path)},
                width=w,height=h,background=stats.pop(None),
                objects=[dict(objectIndex=i,**s) for i,s in stats.items()],
                limitations=["Receiving surface estimates only. Shadows, shading, texture filtering and source Unity geometry may differ.",
                             "Pixel centers and ideal planes/boxes omit GPU rasterization edge rules, jitter, clipping precision and postprocessing.",
                             "A residual on a surface does not establish its cause."])
    args.output.mkdir(parents=True,exist_ok=False)
    (args.output/"results.json").write_text(json.dumps(report,indent=2)+"\n",encoding="utf-8")
    write_rgb(args.output/"surface-index.png",w,h,mask)
    print(json.dumps(report["objects"],indent=2))
if __name__ == "__main__":
    main()
