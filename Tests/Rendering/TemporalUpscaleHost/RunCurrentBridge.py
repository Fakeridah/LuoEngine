"""Build and verify the current temporal renderer in an isolated source snapshot."""
import argparse
import datetime
import hashlib
import html
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

ROOT=Path(__file__).resolve().parents[3]

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def source_paths():
    paths=set()
    for directory in ("Engine/Native/include","Engine/Native/src/third_party/TinyEXR",
                      "Engine/ThirdParty/SMAA","Engine/Shaders",
                      "Engine/Managed/Luo.Engine","Engine/Managed/Luo.Rendering"):
        for p in (ROOT/directory).rglob("*"):
            if p.is_file() and not any(x in ("bin","obj","__pycache__") for x in p.parts):
                paths.add(p)
    for pattern in ("renderer*","exr_texture.h","luo_error.h"):
        paths.update(p for p in (ROOT/"Engine/Native/src").glob(pattern) if p.is_file())
    for name in ("Apps/Player/RendererBridge.cs","Tests/Gameplay/BoxTestWorld.cs",
                 "Tests/Rendering/CMakeLists.txt","Tests/Rendering/RenderingTests.cpp",
                 "Tests/Rendering/CaptureNative.cpp","Tests/Rendering/DeferredParity.cpp",
                 "Tests/Rendering/TemporalUpscaleParity.cpp","Tests/Rendering/VideoTexture/VideoFixture.cpp",
                 "Tests/Rendering/TemporalUpscaleHost/BridgeProbe.cs.template",
                 "Tests/Rendering/TemporalUpscaleHost/RunCurrentBridge.py",
                 "Tests/Rendering/Capture/CompareCaptures.py"):
        paths.add(ROOT/name)
    return sorted(paths,key=lambda p:p.relative_to(ROOT).as_posix())

def snapshot():
    return {p.relative_to(ROOT).as_posix():sha(p) for p in source_paths()}

def main():
    parser=argparse.ArgumentParser()
    parser.add_argument("--output",type=Path,required=True)
    args=parser.parse_args()
    out=args.output.resolve()
    if out.parent!=ROOT/"Out" or out.exists():
        raise ValueError("Output must be a new directory directly under Out.")
    out.mkdir()
    stage=out/"stage"
    before=snapshot()
    def write(name,data):
        (out/name).write_text(json.dumps(data,indent=2)+"\n",encoding="utf-8")
    write("sources.json",before)
    report={"task":"R-TEMPORAL-CURRENT-20261220-01","time":datetime.datetime.now().astimezone().isoformat(),
            "sourceManifestSha256":sha(out/"sources.json"),"commands":[]}
    def save(): write("batch.json",report)
    def drift():
        after=snapshot()
        return sorted(k for k in before.keys()|after.keys() if before.get(k)!=after.get(k))
    save()
    for name,digest in before.items():
        dst=stage/name
        dst.parent.mkdir(parents=True,exist_ok=True)
        shutil.copy2(ROOT/name,dst)
        if sha(dst)!=digest: raise ValueError("Snapshot copy changed: "+name)
    changed=drift()
    if changed:
        report.update(result="source-drift",changedSources=changed);save();return 1
    vswhere=Path(os.environ["ProgramFiles(x86)"])/"Microsoft Visual Studio/Installer/vswhere.exe"
    vs=subprocess.check_output([str(vswhere),"-latest","-products","*","-requires",
        "Microsoft.VisualStudio.Component.VC.Tools.x86.x64","-property","installationPath"],text=True).strip()
    if not vs: raise ValueError("Visual Studio C++ tools not found.")
    cmake=Path(vs)/"Common7/IDE/CommonExtensions/Microsoft/CMake/CMake/bin/cmake.exe"
    native=out/"native"
    probe=out/"probe"
    probe.mkdir()
    shutil.copy2(stage/"Tests/Rendering/TemporalUpscaleHost/BridgeProbe.cs.template",probe/"Program.cs")
    esc=lambda p:html.escape(str(p),quote=True)
    project=f"""<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0-windows</TargetFramework>
<UseWindowsForms>true</UseWindowsForms><EnableWindowsTargeting>true</EnableWindowsTargeting>
<PlatformTarget>x64</PlatformTarget><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable>
<AllowUnsafeBlocks>true</AllowUnsafeBlocks></PropertyGroup>
<ItemGroup><ProjectReference Include="{esc(stage/'Engine/Managed/Luo.Rendering/Luo.Rendering.csproj')}" />
<Compile Include="{esc(stage/'Apps/Player/RendererBridge.cs')}" Link="RendererBridge.cs" />
<Compile Include="{esc(stage/'Tests/Gameplay/BoxTestWorld.cs')}" Link="BoxTestWorld.cs" /></ItemGroup>
</Project>"""
    (probe/"Probe.csproj").write_text(project,encoding="utf-8")
    host=out/"host"
    host.mkdir()
    def run(label,cmd):
        print("RUN",label,flush=True)
        cmd=list(map(str,cmd))
        with (out/(label+".log")).open("wb") as log:
            process=subprocess.run(cmd,cwd=ROOT,stdout=log,stderr=subprocess.STDOUT)
        changes=drift()
        report["commands"].append({"command":cmd,"exitCode":process.returncode,
            "log":label+".log","changedSources":changes})
        save()
        print("EXIT",process.returncode,"sourceChanges",len(changes),flush=True)
        if process.returncode or changes:
            report["result"]="failed" if process.returncode else "source-drift"
            save();return False
        return True
    commands=[
        ("configure",[cmake,"-S",stage/"Tests/Rendering","-B",native,"-G","Visual Studio 17 2022",
                      "-A","x64","-DCMAKE_GENERATOR_INSTANCE="+vs]),
        ("native-build",[cmake,"--build",native,"--config","Release","--target","LuoCaptureNative","--parallel","8"]),
        ("host-build",["dotnet","build",probe/"Probe.csproj","-c","Release","--artifacts-path",
                        out/"obj","-o",out/"bin"]),
        ("host-probe",["dotnet",out/"bin/Probe.dll",native/"Release/LuoCaptureNative.dll",
                        stage/"Engine/Shaders",host])]
    for label,cmd in commands:
        if not run(label,cmd): return 1
    sys.path.insert(0,str(stage/"Tests/Rendering/Capture"))
    from CompareCaptures import read_rgb
    a=read_rgb(host/"temporal-first.png",512,384)
    b=read_rgb(host/"temporal-stable.png",512,384)
    c=read_rgb(host/"linear.png",512,384)
    def changed(a,b):
        return sum(max(abs(a[i+j]-b[i+j]) for j in range(3))>8 for i in range(0,len(a),3))
    metrics=json.loads((out/"host-probe.log").read_text(encoding="utf-8-sig"))
    if changed(a,b)!=metrics["accumulationPixelsOver8"] or changed(c,b)!=metrics["spatialPixelsOver8"]:
        raise ValueError("Independent GPU image metrics differ.")
    if not all(metrics[k] for k in ("explicitReset","modeReset","planReset")):
        raise ValueError("Temporal reset checks failed.")
    report.update(result="passed",metrics=metrics,
        nativeSha256=sha(native/"Release/LuoCaptureNative.dll"),
        hostSha256=sha(out/"bin/Probe.dll"),
        images={p.name:sha(p) for p in sorted(host.glob("*.png"))})
    save()
    print("Temporal current-source bridge verified.",flush=True)
    return 0

if __name__=="__main__":
    try: sys.exit(main())
    except (OSError,ValueError,KeyError,subprocess.SubprocessError) as e:
        print("Temporal bridge failed:",e,file=sys.stderr);sys.exit(1)
