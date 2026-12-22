"""Compare deferred captures with archived pre-deferred reference frames."""
from pathlib import Path
import argparse, hashlib, json, struct, sys
ROOT=Path(__file__).resolve().parents[3]
EV=Path(__file__).resolve().parent/"Evidence-2026-12-20-r02"
sys.path.insert(0,str(ROOT/"Tests/Rendering/Capture"))
from CompareCaptures import read_rgb
W,H=480,360
CASES=("ao","clipped","cutout","environment","lightmap","lit","msaa","orthographic","probe","skin","temporal","transparent","unlit")
def sha(p): return hashlib.sha256(p.read_bytes()).hexdigest()
def bmp(p):
    b=p.read_bytes()
    if b[:2]!=b"BM" or struct.unpack_from("<H",b,28)[0]!=32 or struct.unpack_from("<I",b,30)[0]!=0:
        raise ValueError("Expected uncompressed 32-bit BMP: "+str(p))
    off=struct.unpack_from("<I",b,10)[0];w,h=struct.unpack_from("<ii",b,18)
    if (w,abs(h))!=(W,H) or len(b)<off+w*abs(h)*4: raise ValueError("Invalid BMP size")
    rows=range(abs(h)) if h<0 else range(abs(h)-1,-1,-1)
    return bytes(c for y in rows for x in range(w) for c in (b[off+(y*w+x)*4+2],b[off+(y*w+x)*4+1],b[off+(y*w+x)*4]))
def compare(candidate=None):
    result={}
    for name in CASES:
        ref=read_rgb(EV/"reference"/(name+".png"),W,H)
        if candidate is not None:
            path=candidate/(name+".bmp")
            if name=="msaa" and not path.exists(): continue
            actual=bmp(path)
        else:
            path=EV/"candidate"/(name+".png")
            if name=="msaa" and not path.exists(): continue
            actual=read_rgb(path,W,H)
        diff=[abs(a-b) for a,b in zip(ref,actual)]
        pixels=[max(diff[i:i+3]) for i in range(0,len(diff),3)]
        result[name]={"mae":sum(diff)/len(diff),"max":max(diff),"pixelsOver8":sum(x>8 for x in pixels)}
        if result[name]["mae"]>.05 or result[name]["max"]>4 or result[name]["pixelsOver8"]:
            raise ValueError("Parity outside tolerance: "+name+" "+str(result[name]))
    return result
def main():
    p=argparse.ArgumentParser()
    p.add_argument("--candidate-dir",type=Path)
    p.add_argument("--check-current",action="store_true")
    a=p.parse_args()
    if a.candidate_dir:
        print(json.dumps(compare(a.candidate_dir),indent=2));return
    manifest=json.loads((EV/"manifest.json").read_text(encoding="utf-8-sig"))
    for n,h in manifest["files"].items():
        if sha(EV/n)!=h: raise ValueError("Evidence changed: "+n)
    if compare()!=manifest["metrics"]: raise ValueError("Metrics differ")
    if a.check_current:
        for n,h in manifest["candidateInputs"].items():
            if sha(ROOT/n)!=h: raise ValueError("Current source changed: "+n)
    print("Deferred parity verified:",len(manifest["metrics"]),"cases")
if __name__=="__main__": main()
