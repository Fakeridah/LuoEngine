"""Compare synthetic Unity samples with the candidate renderer's actual sampler."""
import argparse
from collections import defaultdict
import hashlib
import json
from pathlib import Path
import sys

ROOT=Path(__file__).resolve().parents[3]
HERE=Path(__file__).resolve().parent

def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))

def index(samples):
    result={}
    for s in samples:
        key=tuple(s[k] for k in ("quality","filter","aniso","method","uv","lod"))
        if key in result or s["a"]!=255 or not all(0<=s[c]<=255 for c in "rgb"):
            raise ValueError("Invalid or duplicate sample")
        result[key]=tuple(s[c] for c in "rgb")
    return result

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output",type=Path)
    args=parser.parse_args()
    out=args.output.resolve()
    out.relative_to(ROOT/"Out")
    unity=out/"unity/unity.json"; native=out/"native.json"
    u,n=read(unity),read(native)
    if u["graphicsApi"]!="Direct3D11" or u["device"].casefold()!=n["device"].casefold():
        raise ValueError("Graphics devices differ")
    for captured,source in (
        ("unity/Assets/Editor/FilterParityCapture.cs","Tests/Rendering/TextureFilterParity/Editor/FilterParityCapture.cs"),
        ("unity/Assets/Probe.shader","Tests/Rendering/SamplerProbe/SamplerProbe.shader"),
    ):
        if digest(out/captured)!=digest(ROOT/source):
            raise ValueError("Unity source changed")
    a,b=index(u["samples"]),index(n["samples"])
    expected={(q,f,aniso,m,uv,lod) for q in ("Disable","Enable")
              for f in ("Point","Bilinear","Trilinear") for aniso in (1,4)
              for m in ("level","grad-isotropic","grad-4-to-1") for uv in range(4) for lod in range(6)}
    if set(a)!=expected or set(b)!=expected:
        raise ValueError("Incomplete sample matrix")
    groups=defaultdict(list)
    for key in sorted(expected):
        delta=max(abs(x-y) for x,y in zip(a[key],b[key]))
        groups[key[:4]].append(delta)
    rows=[{"quality":k[0],"filter":k[1],"aniso":k[2],"method":k[3],
           "samples":len(v),"maxChannelDifference":max(v),"different":sum(x>0 for x in v),
           "overOne":sum(x>1 for x in v),"overTwo":sum(x>2 for x in v)}
          for k,v in sorted(groups.items())]
    result={"schema":1,"device":u["device"],"unityVersion":u["unityVersion"],
            "samples":len(expected),"maxChannelDifference":max(x["maxChannelDifference"] for x in rows),
            "overTwo":sum(x["overTwo"] for x in rows),"groups":rows,
            "unitySha256":digest(unity),"nativeSha256":digest(native),
            "sceneManifestSha256":digest(out/"scene-manifest.json"),
            "limits":"Synthetic linear RGBA8 textures and explicit LOD/gradients. Production shader bindings are unverified."}
    result["passed"]=result["overTwo"]==0
    (out/"analysis.json").write_text(json.dumps(result,indent=2)+"\n",encoding="utf-8")
    print("Samples",result["samples"],"maximum channel difference",result["maxChannelDifference"],"over two",result["overTwo"])
    return 0 if result["passed"] else 3

if __name__=="__main__":
    sys.exit(main())
