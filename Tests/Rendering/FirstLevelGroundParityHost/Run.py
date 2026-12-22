"""Measure a ground-color override against the frozen first-level Unity reference."""
import argparse
import hashlib
import html
import json
from pathlib import Path
import shutil
import subprocess
import sys

ROOT=Path(__file__).resolve().parents[3]
TOOL=ROOT/"Tests/Rendering/FirstLevelGroundParityHost"
BASE=ROOT/"Out/FirstLevelReference-20261220-r02"
GROUND=ROOT/"Out/FirstLevelGround-20261220-r05"
CAPTURE=ROOT/"Out/SpriteSliceVerified-20261220-r07/native/Release/LuoCaptureNative.dll"
MANAGED=("Luo.Engine","Luo.Physics","Luo.Audio","Luo.Runtime","Luo.Rendering","LUO.Game")


def sha(path):
    h=hashlib.sha256()
    with path.open("rb") as f:
        for block in iter(lambda:f.read(1024*1024),b""): h.update(block)
    return h.hexdigest()


def require(ok,message):
    if not ok: raise ValueError(message)


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def write(path,value):
    path.write_text(json.dumps(value,indent=2,ensure_ascii=False)+"\n",encoding="utf-8")


def main():
    parser=argparse.ArgumentParser()
    parser.add_argument("--output",type=Path,required=True)
    args=parser.parse_args()
    out=args.output.resolve()
    require(out.parent==(ROOT/"Out").resolve() and not out.exists(),"Output must be a new Out child.")
    out.mkdir()
    base=read(BASE/"batch.json")
    sources=read(BASE/"sources.json")
    require(sha(BASE/"sources.json")==base["sourceManifestSha256"],"Baseline source manifest differs.")
    require(sha(CAPTURE)==base["captureSha256"] and sha(BASE/"bin/LuoNative.dll")==base["physicsSha256"],
            "Native baseline differs.")
    for name,digest in base["artifacts"].items():
        require(sha(BASE/name)==digest,"Baseline artifact differs.")
    ground=read(GROUND/"batch.json")
    require(sha(GROUND/"ground.json")==ground["groundSha256"],"Ground sample differs.")
    def check_stage():
        for name,digest in sources.items():
            require(sha(BASE/"stage"/name)==digest,"Frozen baseline source differs.")
    check_stage()
    inputs=[TOOL/"Program.cs",Path(__file__).resolve(),BASE/"batch.json",BASE/"sources.json",
            BASE/"pose.json",BASE/"native.png",BASE/"unity.png",BASE/"unity-info.json",
            GROUND/"batch.json",GROUND/"ground.json",CAPTURE,BASE/"bin/LuoNative.dll",
            *[BASE/("bin/"+name+".dll") for name in MANAGED]]
    def snapshot(): return {str(p):sha(p) for p in inputs}
    before=snapshot()
    write(out/"sources.json",before)
    report={"task":"R-FIRST-LEVEL-COLOR-PARITY-20261220-01","sourceManifestSha256":sha(out/"sources.json"),
            "baselineSourceManifestSha256":base["sourceManifestSha256"],"commands":[]}
    def save(): write(out/"batch.json",report)
    def check():
        check_stage()
        require(snapshot()==before,"Experiment sources changed.")
    def run(label,cmd):
        cmd=list(map(str,cmd))
        print("RUN",label,flush=True)
        with (out/(label+".log")).open("wb") as log:
            p=subprocess.run(cmd,cwd=ROOT,stdout=log,stderr=subprocess.STDOUT)
        report["commands"].append({"command":cmd,"exitCode":p.returncode,"log":label+".log"})
        save()
        check()
        require(p.returncode==0,label+" failed.")
    save()
    host=out/"host";host.mkdir()
    shutil.copy2(TOOL/"Program.cs",host/"Program.cs")
    esc=lambda p:html.escape(str(p),quote=True)
    refs="\n".join(f'<Reference Include="{name}"><HintPath>{esc(BASE/("bin/"+name+".dll"))}</HintPath></Reference>'
                    for name in MANAGED)
    project=f"""<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0-windows</TargetFramework>
<UseWindowsForms>true</UseWindowsForms><EnableWindowsTargeting>true</EnableWindowsTargeting>
<PlatformTarget>x64</PlatformTarget><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable>
<AllowUnsafeBlocks>true</AllowUnsafeBlocks></PropertyGroup>
<ItemGroup>{refs}
<Compile Include="{esc(BASE/'stage/Apps/Player/RendererBridge.cs')}" Link="RendererBridge.cs" />
</ItemGroup></Project>"""
    (host/"Host.csproj").write_text(project,encoding="utf-8")
    run("build",["dotnet","build",host/"Host.csproj","-c","Release","--artifacts-path",out/"obj","-o",out/"bin"])
    shutil.copy2(BASE/"bin/LuoNative.dll",out/"bin/LuoNative.dll")
    shutil.copy2(CAPTURE,out/"bin/LuoCaptureNative.dll")
    run("render",["dotnet",out/"bin/Host.dll",BASE/"stage/Games/LUO/LUO.luoproject",
        out/"bin/LuoCaptureNative.dll",BASE/"stage/Engine/Shaders",out,GROUND/"ground.json"])
    sys.path.insert(0,str(BASE/"stage/Tests/Rendering/Capture"))
    from CompareCaptures import read_rgb
    images={n:read_rgb(out/n,640,360) for n in ("native-before.png","native-corrected.png","native-restored.png")}
    reference=read_rgb(BASE/"unity.png",640,360)
    old=read_rgb(BASE/"native.png",640,360)
    def compare(a,b):
        return {"meanAbsoluteRgb":[sum(abs(a[i+j]-b[i+j]) for i in range(0,len(a),3))/(640*360)
                                   for j in range(3)],
                "pixelsOver8":sum(max(abs(a[i+j]-b[i+j]) for j in range(3))>8
                                  for i in range(0,len(a),3))}
    metrics={"beforeVsUnity":compare(images["native-before.png"],reference),
             "correctedVsUnity":compare(images["native-corrected.png"],reference),
             "beforeVsBaseline":compare(images["native-before.png"],old),
             "restoredVsBefore":compare(images["native-restored.png"],images["native-before.png"])}
    require(metrics["beforeVsBaseline"]["pixelsOver8"]==0 and
            metrics["restoredVsBefore"]["pixelsOver8"]==0,"Baseline or restore differs.")
    report.update(result="passed",metrics=metrics,
        artifacts={p.name:sha(p) for p in sorted(out.glob("*.png"))})
    save()
    print(json.dumps(metrics),flush=True)
    return 0


if __name__=="__main__":
    try: sys.exit(main())
    except (OSError,ValueError,KeyError,subprocess.SubprocessError) as e:
        print("Ground parity experiment failed:",e,file=sys.stderr);sys.exit(1)

