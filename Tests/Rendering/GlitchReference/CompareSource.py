"""Compare the renderer with a GPU translation generated from the Unity Glitch source."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil
import struct
import subprocess
import zlib

SOURCE_SHA="5f993c8dcd30c49d517512dd0b8b50eacaa97610abca08a5242c062a6da1637e"

def sha(data):
    return hashlib.sha256(data).hexdigest()

def make_fixture(root):
    root.mkdir()
    n=256
    def chunk(tag,data):
        return struct.pack(">I",len(data))+tag+data+struct.pack(">I",zlib.crc32(tag+data)&0xffffffff)
    pixels=bytearray()
    for y in range(n):
        pixels.append(0)
        for x in range(n):
            pixels.extend((x,y,48 if ((x//32+y//32)&1)==0 else 208,255))
    png=b"\x89PNG\r\n\x1a\n"+chunk(b"IHDR",struct.pack(">IIBBBBB",n,n,8,6,0,0,0))
    png+=chunk(b"IDAT",zlib.compress(pixels))+chunk(b"IEND",b"")
    (root/"opaque.png").write_bytes(png)
    (root/"quad.obj").write_text(
        "v -0.8 -0.8 3\nv 0.8 -0.8 3\nv 0.8 0.8 3\nv -0.8 0.8 3\n"
        "vt 0 0\nvt 1 0\nvt 1 1\nvt 0 1\nvn 0 0 -1\nf 1/1/1 2/2/1 3/3/1 4/4/1\n",encoding="utf-8")

def translate(source):
    start=source.index(" float random(float2 p)")
    end=source.index("ENDCG",start)
    body=source[start:end]
    old="fixed4 frag (v2f i) : SV_Target"
    if body.count(old)!=1 or body.count("float2 uv = i.uv;")!=1:
        raise ValueError("Unexpected Unity fragment signature")
    body=body.replace(old,"float4 ReferenceGlitch(float2 uv)").replace("float2 uv = i.uv;","")
    body=body.replace("_Time.y","SurfaceTime").replace("_ScreenParams.x","TargetSize.x")
    body=body.replace("_ScreenParams.y","TargetSize.y").replace("fixed4","float4")
    body=body.replace("tex2D(_MainTex,","ReferenceSample(")
    for old,new in [("random","RefRandom"),("noise","RefNoise"),("fbm","RefFbm")]:
        body=re.sub(r"\b"+old+r"\(",new+"(",body)
    return """cbuffer SurfaceEffect : register(b6)
{
    float4 SurfaceUvScaleOffset;
    float SurfaceTime; int SurfaceKind; float2 SurfacePad;
};
float4 ReferenceSample(float2 uv)
{
    if (!(TextureFlags & HasBase)) return 1.0.xxxx;
    return BaseMap.Sample(MaterialSampler,float2(uv.x,1-uv.y));
}
"""+body+"""
float4 PSSurfaceEffect(PixelInput input) : SV_Target
{
    float2 uv=float2(input.uv.x,1-input.uv.y)*SurfaceUvScaleOffset.xy+SurfaceUvScaleOffset.zw;
    return ReferenceGlitch(uv);
}
"""

def main():
    p=argparse.ArgumentParser()
    for name in ("source","shaders","exe","capture","output"):
        p.add_argument("--"+name,type=Path,required=True)
    a=p.parse_args()
    source,shaders,exe,capture,out=(getattr(a,n).resolve() for n in ("source","shaders","exe","capture","output"))
    raw=source.read_bytes()
    if sha(raw)!=SOURCE_SHA: raise ValueError("Unity Glitch source hash changed")
    out.mkdir(parents=True,exist_ok=False)
    reference=out/"shaders"
    reference.mkdir()
    for shader in shaders.glob("*.hlsl"): shutil.copy2(shader,reference/shader.name)
    translated=translate(raw.decode("utf-8-sig"))
    (reference/"SurfaceEffects.hlsl").write_text(translated,encoding="utf-8")
    fixture=out/"fixture"
    make_fixture(fixture)
    for name,shader_dir in [("actual",shaders),("reference",reference)]:
        subprocess.run([str(exe),str(shader_dir),str(capture),str(fixture),str(out/name)],check=True)
    results=[]
    for actual in sorted((out/"actual").glob("*.rgba")):
        a=actual.read_bytes()
        b=(out/"reference"/actual.name).read_bytes()
        if len(a)!=len(b) or len(a)%4: raise ValueError("Invalid readback size")
        delta=[abs(x-y) for i,(x,y) in enumerate(zip(a,b)) if i%4!=3]
        changed=sum(a[i:i+3]!=b[i:i+3] for i in range(0,len(a),4))
        results.append(dict(case=actual.stem,meanRgbByte=sum(delta)/len(delta),
                            maxRgbByte=max(delta),changedPixels=changed,pixels=len(a)//4))
    if len(results)!=12: raise ValueError("Missing reference frames")
    limit=0.5
    controls=[]
    for size in ("256x256","317x181"):
        frames=[(out/"reference"/(size+"-case"+str(i)+".rgba")).read_bytes() for i in (0,2,4)]
        visible=sum(any(frames[0][i:i+3]) for i in range(0,len(frames[0]),4))
        motion=max(sum(frames[0][i:i+3]!=f[i:i+3] for i in range(0,len(f),4)) for f in frames[1:])
        controls.append(dict(size=size,nonBlackPixels=visible,animatedPixels=motion))
    passed=all(c["meanRgbByte"]<=limit for c in results) and all(
        c["nonBlackPixels"]>1000 and c["animatedPixels"]>50 for c in controls)
    report=dict(sourceSha256=sha(raw),translatedSha256=sha(translated.encode("utf-8")),
        productionShaderSha256=sha((shaders/"SurfaceEffects.hlsl").read_bytes()),
        maxMeanRgbByte=limit,passed=passed,controls=controls,cases=results)
    (out/"results.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
    print(json.dumps(report,indent=2))
    return 0 if passed else 1

if __name__=="__main__":
    raise SystemExit(main())
