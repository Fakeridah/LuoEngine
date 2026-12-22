"""Verify temporal upscaling captures and archived GPU evidence."""
from pathlib import Path
from math import log10, sqrt
import argparse, hashlib, json, struct, sys

ROOT=Path(__file__).resolve().parents[3]
EVIDENCE=Path(__file__).resolve().parent/"Evidence-2026-12-20-r02"
sys.path.insert(0,str(ROOT/"Tests/Rendering/Capture"))
from CompareCaptures import read_rgb, write_rgb

W,H=640,480
CASES=("reference","reference-moved","linear","fsr","temporal-first","temporal-8","temporal-32",
       "temporal-moved-1","temporal-moved-32","temporal-moved-reset")

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def read_bmp(path):
    b=path.read_bytes()
    if b[:2]!=b"BM" or struct.unpack_from("<H",b,28)[0]!=32 or struct.unpack_from("<I",b,30)[0]!=0:
        raise ValueError("Expected uncompressed 32-bit BMP: "+str(path))
    off=struct.unpack_from("<I",b,10)[0]
    w,h=struct.unpack_from("<ii",b,18)
    if (w,abs(h))!=(W,H) or len(b)<off+w*abs(h)*4:
        raise ValueError("Invalid BMP dimensions")
    rows=range(H) if h<0 else range(H-1,-1,-1)
    return bytes(c for y in rows for x in range(W)
                 for c in (b[off+(y*W+x)*4+2],b[off+(y*W+x)*4+1],b[off+(y*W+x)*4]))

def measure(images):
    result={}
    for name in CASES[2:]:
        a=images["reference-moved" if "moved" in name else "reference"]
        b=images[name]
        delta=[abs(x-y) for x,y in zip(a,b)]
        mse=sum(d*d for d in delta)/len(delta)
        result[name]={"mae":round(sum(delta)/len(delta),4),
                      "psnrDb":round(20*log10(255/sqrt(mse)),4) if mse else None,
                      "channelsOver16":sum(d>16 for d in delta)}
    if result["temporal-32"]["mae"]>=result["linear"]["mae"]:
        raise ValueError("Stable temporal result did not improve the fixed scene")
    if result["temporal-moved-32"]["mae"]>=result["temporal-moved-reset"]["mae"]:
        raise ValueError("Moved temporal result did not settle")
    return result

def main():
    parser=argparse.ArgumentParser()
    parser.add_argument("--capture-dir",type=Path)
    parser.add_argument("--convert-dir",type=Path)
    parser.add_argument("--check-current",action="store_true")
    args=parser.parse_args()
    if args.capture_dir:
        images={n:read_bmp(args.capture_dir/(n+".bmp")) for n in CASES}
        if args.convert_dir:
            args.convert_dir.mkdir(parents=True,exist_ok=True)
            for n,data in images.items(): write_rgb(args.convert_dir/(n+".png"),W,H,data)
        print(json.dumps(measure(images),indent=2))
        return
    manifest=json.loads((EVIDENCE/"manifest.json").read_text(encoding="utf-8-sig"))
    for name,digest in manifest["files"].items():
        if sha(EVIDENCE/name)!=digest: raise ValueError("Evidence changed: "+name)
    run=json.loads((EVIDENCE/"run-manifest.json").read_text(encoding="utf-8-sig"))
    sources=json.loads((EVIDENCE/"source-manifest.json").read_text(encoding="utf-8-sig"))["files"]
    if sha(EVIDENCE/"source-manifest.json")!=run["sourceManifestSha256"]:
        raise ValueError("Source manifest mismatch")
    if sha(EVIDENCE/"original-contract.cs.txt")!=sources["Engine/Managed/Luo.Engine/RenderContracts.cs"]:
        raise ValueError("Original contract mismatch")
    if sha(EVIDENCE/"effective-contract.cs.txt")!=run["contractSha256"]:
        raise ValueError("Effective contract mismatch")
    if sha(EVIDENCE/"probe.cs.txt")!=sources["Tests/Rendering/TemporalUpscaleHost/BridgeProbe.cs.template"]:
        raise ValueError("Probe source mismatch")
    images={n:read_rgb(EVIDENCE/"images"/(n+".png"),W,H) for n in CASES}
    if measure(images)!=manifest["metrics"]: raise ValueError("Image metrics changed")
    host=manifest["hostResult"]
    if host!=run["result"]: raise ValueError("Host result mismatch")
    first=read_rgb(EVIDENCE/"host"/"temporal-first.png",512,384)
    stable=read_rgb(EVIDENCE/"host"/"temporal-stable.png",512,384)
    linear=read_rgb(EVIDENCE/"host"/"linear.png",512,384)
    def changed(a,b):
        return sum(max(abs(a[i+j]-b[i+j]) for j in range(3))>8 for i in range(0,len(a),3))
    if changed(first,stable)!=host["accumulationPixelsOver8"] or changed(linear,stable)!=host["spatialPixelsOver8"]:
        raise ValueError("Host image metrics changed")
    if not (host["explicitReset"] and host["modeReset"] and host["planReset"]
            and host["accumulationPixelsOver8"]>50 and host["spatialPixelsOver8"]>100):
        raise ValueError("Host checks failed")
    if args.check_current:
        for name,digest in manifest["currentInputs"].items():
            actual=sha(ROOT/name)
            if actual!=digest and not (name=="Engine/Managed/Luo.Engine/RenderContracts.cs"
                                       and actual==run["contractSha256"]):
                raise ValueError("Current input changed: "+name)
    print("Temporal upscale evidence verified.")
if __name__=="__main__":
    main()
