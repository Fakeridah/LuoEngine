"""Compare archived first-level normal variants within estimated surface masks."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

ROOT=Path(__file__).resolve().parents[3]
sys.path.insert(0,str(ROOT/"Tests/Rendering/Capture"))
from CompareCaptures import read_rgb
OLD=ROOT/"Out/FirstLevelStaticSurface-20261220-r05"
REF=ROOT/"Out/FirstLevelReference-20261220-r05"
MASK=ROOT/"Out/FirstLevelSurfaceAttributionEvidenceR32-20261221-01"
RELEASE=ROOT/"Out/RenderingReleaseR32-20261221-r01"
PACKAGE=ROOT/"Out/release/LuoEngine-preview-20261221-r32"
PALETTE=[(230,75,60),(65,150,235),(75,190,100),(240,185,60),(185,90,210),
         (50,205,190),(240,130,65),(125,125,240),(200,200,200)]
MODES=("converted","no-normal","flip-normal","flip-x","flip-xy","half-normal","quarter-normal","flip-y-half")

def sha(p):
    return hashlib.sha256(p.read_bytes()).hexdigest().upper()

def load(p):
    return json.loads(p.read_text(encoding="utf-8-sig"))

def require(ok,message):
    if not ok: raise ValueError(message)

def summarize(image,reference,labels,baseline,count):
    require(len(image)==len(reference)==len(baseline)==len(labels)*3,"Image size mismatch")
    rows=[dict(pixels=0,sumAbsRgb=[0,0,0],over8=0,over32=0,over64=0,peak=0,
               improved=0,worsened=0,unchanged=0) for _ in range(count)]
    for i,label in enumerate(labels):
        j=3*i
        r=rows[label]
        errors=[abs(image[j+c]-reference[j+c]) for c in range(3)]
        d=max(errors)
        old=max(abs(baseline[j+c]-reference[j+c]) for c in range(3))
        r["pixels"]+=1
        for c in range(3): r["sumAbsRgb"][c]+=errors[c]
        r["over8"]+=d>8
        r["over32"]+=d>32
        r["over64"]+=d>64
        r["peak"]=max(r["peak"],d)
        r["improved" if d<old else "worsened" if d>old else "unchanged"]+=1
    for r in rows:
        n=r["pixels"]
        r["meanAbsoluteRgb"]=[v/n if n else 0 for v in r.pop("sumAbsRgb")]
        r["meanAbsoluteRgbAverage"]=sum(r["meanAbsoluteRgb"])/3
    return rows

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("output",type=Path)
    a=p.parse_args()
    require(sha(OLD/"batch.json")=="68D245338CFAFA3BA3ACC42946369F499B3CDE8D8DCE99B63FF7608D490691F7","Historical batch changed")
    require(sha(REF/"batch.json")=="CEB3F32BB50173243CEAA8EF670B6471D24435BFC0F9CB85A5FCAE4D1B2ABA5D","Reference batch changed")
    require(sha(MASK/"manifest.json")=="77E518DB868E41C2E89F5AF308E012E03E02954CE70FCE48F620B004806AC7A6","Mask manifest changed")
    require(sha(RELEASE/"manifest.json")=="E52B6FC7C31A0DB43E567E31F2D3F4C7292258559571C835E925EC93750AC6F6","Release manifest changed")
    old,ref,mask=load(OLD/"batch.json"),load(REF/"batch.json"),load(MASK/"manifest.json")["files"]
    require(sha(OLD/"sources.json")==old["sourceManifestSha256"].upper(),"Historical sources changed")
    require(sha(REF/"sources.json")==ref["sourceManifestSha256"].upper(),"Reference sources changed")
    level=REF/"stage/Games/LUO/Levels/FirstLevel.json"
    require(sha(level)==load(OLD/"sources.json")["frozen/Games/LUO/Levels/FirstLevel.json"].upper(),"Historical level changed")
    require(sha(level)==load(REF/"sources.json")["Games/LUO/Levels/FirstLevel.json"].upper(),"Reference level changed")
    new=PACKAGE/"Games/LUO/Levels/FirstLevel.json"
    require(sha(new)=="83516BA37663699D538BC2E4191EFF20EF7CA4DCD9BAFD28EDA66A98C28E9A5F","Published level changed")
    old_obj,new_obj=load(level)["objects"],load(new)["objects"]
    require(len(old_obj)==len(new_obj)==9 and all(all(x[k]==y[k] for k in
            ("name","position","rotation","scale","mesh")) for x,y in zip(old_obj,new_obj)),
            "Static geometry differs")
    pose=OLD/"pose.json"
    require(sha(pose)==old["artifacts"]["pose.json"].upper(),"Historical pose changed")
    require(sha(REF/"pose.json")==ref["artifacts"]["pose.json"].upper(),"Reference pose changed")
    fields=("position","rotation","verticalFov","near","far","width","height")
    require(all(load(pose)[k]==load(REF/"pose.json")[k] for k in fields),"Camera poses differ")
    unity=REF/"unity.png"
    require(sha(unity)==ref["artifacts"]["unity.png"].upper(),"Unity reference changed")
    mask_path=MASK/"analysis/surface-index.png"
    require(sha(mask_path)==mask[mask_path.relative_to(ROOT).as_posix()].upper(),"Surface mask changed")
    mask_bytes=read_rgb(mask_path,640,360)
    lut={bytes(c):i for i,c in enumerate(PALETTE)}
    lut[bytes((0,0,0))]=9
    labels=[lut[mask_bytes[i:i+3]] for i in range(0,len(mask_bytes),3)]
    reference=read_rgb(unity,640,360)
    inputs={}
    images={}
    for mode in MODES:
        name="native-converted.png" if mode=="converted" else "variants/"+mode+".png"
        path=OLD/name
        require(sha(path)==old["artifacts"][name].upper(),"Historical image changed: "+name)
        inputs[name]=sha(path)
        images[mode]=read_rgb(path,640,360)
    baseline=images["converted"]
    rows={mode:summarize(image,reference,labels,baseline,10) for mode,image in images.items()}
    report={"scope":"Archived global normal variants grouped by estimated receiving surface",
            "historicalBatchSha256":sha(OLD/"batch.json"),"referenceBatchSha256":sha(REF/"batch.json"),
            "maskManifestSha256":sha(MASK/"manifest.json"),"releaseManifestSha256":sha(RELEASE/"manifest.json"),
            "images":inputs,"objects":[o["name"] for o in new_obj]+["background"],"results":rows,
            "limitations":["Each variant changes all normal-mapped surfaces together.",
              "The historical renderer and source differ from r32. Geometry and camera fields were matched.",
              "Surface labels use ideal pixel-center visibility and may differ at edges.",
              "Lower error for a variant does not establish the correct normal convention."]}
    a.output.mkdir(parents=True,exist_ok=False)
    (a.output/"results.json").write_text(json.dumps(report,indent=2)+"\n",encoding="utf-8")
    print("Compared",len(rows),"variants across",len(new_obj),"static surfaces")
if __name__=="__main__":
    main()
