"""Verify HUD capture images, source hashes and font measurements."""
import argparse
import hashlib
import json
import math
from pathlib import Path, PurePosixPath
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "Capture"))
from CompareCaptures import read_rgb

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def relative(name):
    p = PurePosixPath(name)
    if p.is_absolute() or ".." in p.parts or ":" in name or chr(92) in name:
        raise ValueError("Unsafe path " + name)
    return Path(*p.parts)

def close(a, b):
    return math.isfinite(a) and math.isfinite(b) and abs(a-b) <= 1e-4

def verify_transitions(capture, rows):
    expected={(name,w,h) for name in ("timer","speed","paused","hidden")
              for w,h in ((800,600),(960,540),(900,900))}
    if len(rows)!=len(expected) or {(r["name"],r["width"],r["height"]) for r in rows}!=expected:
        raise ValueError("Incomplete HUD transitions.")
    bases={}
    for r in rows:
        name,w,h=r["name"],r["width"],r["height"]
        base=f"transition-base-{w}x{h}.png"
        file=f"transition-{name}-{w}x{h}.png"
        if r["baseFile"]!=base or r["file"]!=file:
            raise ValueError("Unexpected transition image path.")
        for f,key in ((base,"baseSha256"),(file,"sha256")):
            if sha(capture/f)!=r[key]: raise ValueError("Transition image changed: "+f)
        if (w,h) not in bases: bases[w,h]=read_rgb(capture/base,w,h)
        a=bases[w,h]
        b=read_rgb(capture/file,w,h)
        boxes=r["boxes"]
        if not boxes or any(len(box)!=4 or not (0<=box[0]<box[2]<=w and 0<=box[1]<box[3]<=h) for box in boxes):
            raise ValueError("Invalid transition bounds.")
        changed=outside=0
        for i in range(0,len(a),3):
            if max(abs(a[i]-b[i]),abs(a[i+1]-b[i+1]),abs(a[i+2]-b[i+2]))<=8: continue
            changed+=1
            x=(i//3)%w
            y=(i//3)//w
            if not any(l<=x<right and top<=y<bottom for l,top,right,bottom in boxes): outside+=1
        if changed!=r["changedPixels"] or changed<10 or outside!=r["outsidePixels"] or outside!=0 or r["stableChangedPixels"]!=0:
            raise ValueError("Transition pixel mismatch: "+file)

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    for name in ("capture","source-root","reference"):
        parser.add_argument("--"+name,type=Path,required=True)
    for name in ("unity-source","font-root","arial","native","game-assembly"):
        parser.add_argument("--"+name,type=Path)
    parser.add_argument("--require-transitions",action="store_true")
    a=parser.parse_args()
    manifest=json.loads((a.capture/"manifest.json").read_text(encoding="utf-8-sig"))
    reference=json.loads(a.reference.read_text(encoding="utf-8-sig"))
    for name,digest in manifest["sourceHashes"].items():
        if sha(a.source_root/relative(name))!=digest: raise ValueError("Source changed: "+name)
    for path,key in ((a.arial,"fontSha256"),(a.native,"nativeSha256"),(a.game_assembly,"gameAssemblySha256")):
        if path and sha(path)!=manifest[key]: raise ValueError("Binary or font changed: "+str(path))
    comp=manifest["unityComparison"]
    if not comp or sha(a.reference)!=comp["referenceSha256"]: raise ValueError("Reference changed.")
    if a.font_root and sha(a.font_root/"Games/LUO/Content/UI/NotoSansCJKsc-Regular.otf")!=comp["notoFontSha256"]:
        raise ValueError("Noto font changed.")
    if a.unity_source:
        for name,key in (("Assets/Ridah/RidahPlayer/Movement/GokzHud.cs","sourceSha256"),
                         ("Assets/Ridah/RidahPlayer/Prefabs/Player.prefab","prefabSha256")):
            if sha(a.unity_source/name)!=reference[key]: raise ValueError("Unity source changed: "+name)
    rows=comp["rows"]
    if len(rows)!=70 or len(reference["records"])!=70: raise ValueError("Incomplete font matrix.")
    for row,source in zip(rows,reference["records"]):
        if row["Text"]!=source["text"] or row["Size"]!=source["size"]: raise ValueError("Font sample mismatch.")
        for actual,expected in (
            (row["unityWidth"],source["width"]),(row["unityLineAdvance"],source["lineAdvance"]),
            (row["widthError"],abs(row["nativeWidth"]-source["width"])),
            (row["lineError"],abs(row["nativeLineAdvance"]-source["lineAdvance"])),
            (row["notoWidthError"],abs(row["notoWidth"]-source["width"]))):
            if not close(actual,expected): raise ValueError("Font error mismatch.")
    for key,field in (("meanWidthError","widthError"),("meanLineError","lineError")):
        if not close(comp[key],sum(row[field] for row in rows)/len(rows)): raise ValueError("Font summary mismatch.")
    for m in manifest["textMetrics"]:
        if m["paddedDifferences"]>24 or m["lineAdvance"]<=0: raise ValueError("Padded text comparison failed.")
    expected={(name,w,h) for name in ("center","airborne","airborne-cjk","bottom","panels")
              for w,h in ((800,600),(960,540),(900,900))}
    records=manifest["records"]
    if len(records)!=len(expected) or {(r["name"],r["width"],r["height"]) for r in records}!=expected:
        raise ValueError("Incomplete HUD images.")
    for r in records:
        name=f'{r["name"]}-{r["width"]}x{r["height"]}.png'
        if r["file"]!=name or sha(a.capture/name)!=r["sha256"]: raise ValueError("Image changed: "+name)
        rgb=read_rgb(a.capture/name,r["width"],r["height"])
        bright=sum(1 for x,y,z in zip(rgb[::3],rgb[1::3],rgb[2::3]) if x>100 or y>100 or z>100)
        if bright!=r["brightPixels"] or bright<100: raise ValueError("Image pixel count mismatch: "+name)
    if "transitions" in manifest or a.require_transitions:
        verify_transitions(a.capture,manifest["transitions"])
    print(f"Verified {len(records)} images, {len(rows)} font samples and {len(manifest['sourceHashes'])} sources.")

if __name__=="__main__":
    try: main()
    except (ValueError,OSError,KeyError,TypeError) as e:
        print("HUD verification failed:",e,file=sys.stderr)
        sys.exit(1)
