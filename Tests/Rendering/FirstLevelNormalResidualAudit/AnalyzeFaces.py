"""Split archived normal-variant measurements by ideal cube face."""
import argparse
import importlib.util
import json
import math
from pathlib import Path

from Analyze import ROOT, OLD, REF, MASK, PALETTE, MODES, sha, load, require, read_rgb, summarize

def module(name,path):
    spec=importlib.util.spec_from_file_location(name,path)
    result=importlib.util.module_from_spec(spec)
    spec.loader.exec_module(result)
    return result

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output",type=Path)
    args=parser.parse_args()
    geo=module("surface_geometry",ROOT/"Tests/Rendering/FirstLevelSurfaceAttribution/Analyze.py")
    require(sha(OLD/"batch.json")=="68D245338CFAFA3BA3ACC42946369F499B3CDE8D8DCE99B63FF7608D490691F7","Historical batch changed")
    require(sha(REF/"batch.json")=="CEB3F32BB50173243CEAA8EF670B6471D24435BFC0F9CB85A5FCAE4D1B2ABA5D","Reference batch changed")
    require(sha(MASK/"manifest.json")=="77E518DB868E41C2E89F5AF308E012E03E02954CE70FCE48F620B004806AC7A6","Mask manifest changed")
    require(sha(OLD/"sources.json")==load(OLD/"batch.json")["sourceManifestSha256"].upper(),"Sources changed")
    level=REF/"stage/Games/LUO/Levels/FirstLevel.json"
    require(sha(level)==load(OLD/"sources.json")["frozen/Games/LUO/Levels/FirstLevel.json"].upper(),"Level changed")
    require(sha(OLD/"pose.json")==load(OLD/"batch.json")["artifacts"]["pose.json"].upper(),"Pose changed")
    require(sha(REF/"pose.json")==load(REF/"batch.json")["artifacts"]["pose.json"].upper(),"Reference pose changed")
    pose=load(OLD/"pose.json")
    require(all(pose[k]==load(REF/"pose.json")[k] for k in
                ("position","rotation","verticalFov","near","far","width","height")),"Poses differ")
    objects=load(level)["objects"]
    prepared=geo.prepare(objects,pose)
    mask_path=MASK/"analysis/surface-index.png"
    require(sha(mask_path)==load(MASK/"manifest.json")["files"][mask_path.relative_to(ROOT).as_posix()],"Mask changed")
    mask=read_rgb(mask_path,640,360)
    lut={bytes(c):i for i,c in enumerate(PALETTE)}
    lut[bytes((0,0,0))]=9
    faces=[(i,f) for i in (1,4) for f in ("-x","+x","-y","+y","-z","+z")]+[(8,"+y")]
    face_index={key:i+1 for i,key in enumerate(faces)}
    labels=[]
    f=1/math.tan(math.radians(pose["verticalFov"])/2)
    fx=f*360/640
    for pixel in range(640*360):
        index=lut[mask[3*pixel:3*pixel+3]]
        if index not in (1,4,8):
            labels.append(0)
            continue
        x,y=pixel%640,pixel//640
        cx=(2*(x+.5)/640-1)/fx
        cy=(1-2*(y+.5)/360)/f
        _,mesh,origin,(right,up,forward)=prepared[index]
        direction=tuple(cx*a+cy*b+c for a,b,c in zip(right,up,forward))
        if mesh=="plane":
            face="+y"
        else:
            entries=[min((-.5-o)/d,(.5-o)/d) if abs(d)>=1e-12 else -math.inf
                     for o,d in zip(origin,direction)]
            axis=max(range(3),key=lambda i:entries[i])
            face=("-" if direction[axis]>0 else "+")+"xyz"[axis]
            require(geo.hit_cube(origin,direction,pose["near"],pose["far"]) is not None,"Invalid cube hit")
        labels.append(face_index[index,face])
    unity_path=REF/"unity.png"
    require(sha(unity_path)==load(REF/"batch.json")["artifacts"]["unity.png"].upper(),"Reference changed")
    reference=read_rgb(unity_path,640,360)
    batch=load(OLD/"batch.json")["artifacts"]
    images={}
    for mode in MODES:
        name="native-converted.png" if mode=="converted" else "variants/"+mode+".png"
        path=OLD/name
        require(sha(path)==batch[name].upper(),"Variant changed: "+name)
        images[mode]=read_rgb(path,640,360)
    rows={mode:summarize(image,reference,labels,images["converted"],len(faces)+1)
          for mode,image in images.items()}
    result={"scope":"Ideal face masks for historical global normal variants",
            "faces":[{"label":i+1,"objectIndex":index,"face":face} for i,(index,face) in enumerate(faces)],
            "otherLabel":0,"results":rows,
            "limitations":["Face labels use ideal pixel centers and can differ at raster edges.",
                           "Variants change all normal-mapped surfaces together.",
                           "Historical render source differs from r32."]}
    args.output.mkdir(parents=True,exist_ok=False)
    (args.output/"results.json").write_text(json.dumps(result,indent=2)+"\n",encoding="utf-8")
    print("Compared",len(MODES),"variants across",len(faces),"estimated faces")
if __name__=="__main__":
    main()
