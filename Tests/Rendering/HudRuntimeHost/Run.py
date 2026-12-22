"""Build and run the isolated first-level HUD bridge probe."""
import argparse
import datetime
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys

root=Path(__file__).resolve().parents[3]

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def sources():
    paths=set()
    for directory in ("Engine/Managed","Games/LUO","Engine/Native","Engine/Shaders","Tests/Rendering/HudRuntimeHost"):
        for p in (root/directory).rglob("*"):
            if not p.is_file() or any(x in ("bin","obj","__pycache__") for x in p.parts): continue
            if p.suffix.lower() in (".cs",".csproj",".cpp",".h",".hpp",".hlsl",".py",".json",".luoproject",".otf",".ttf",".png",".obj"):
                paths.add(p)
    paths.add(root/"Apps/Player/RendererBridge.cs")
    return {p.relative_to(root).as_posix():sha(p) for p in sorted(paths)}

def main():
    parser=argparse.ArgumentParser()
    parser.add_argument("--output",type=Path,required=True)
    args=parser.parse_args()
    out=args.output.resolve()
    if out.parent!=root/"Out" or out.exists(): raise ValueError("Output must be a new directory under Out.")
    out.mkdir()
    before=sources()
    (out/"sources.json").write_text(json.dumps(before,indent=2)+"\n",encoding="utf-8")
    old=root/"Tests/Rendering/SpriteSliceHost/Evidence-2026-12-20-r07"
    prior=json.loads((old/"sources.json").read_text(encoding="utf-8-sig"))
    native_diff=[p for p,h in before.items() if (p.startswith("Engine/Native/") or p.startswith("Engine/Shaders/")) and prior.get(p)!=h]
    native_root=root/"Out/SpriteSliceVerified-20261220-r07"
    capture=native_root/"native/Release/LuoCaptureNative.dll"
    physics=native_root/"production-native/Release/LuoNative.dll"
    native_info=json.loads((old/"run.json").read_text(encoding="utf-8-sig"))
    report={"task":"R-HUD-RUNTIME-20261220-01","time":datetime.datetime.now().astimezone().isoformat(),
            "sourceManifestSha256":sha(out/"sources.json"),"captureSha256":sha(capture),
            "physicsSha256":sha(physics),"nativeSourceDifferences":native_diff,"commands":[]}
    def save(): (out/"batch.json").write_text(json.dumps(report,indent=2)+"\n",encoding="utf-8")
    save()
    if native_diff or report["captureSha256"]!=native_info["captureNativeSha256"] or report["physicsSha256"]!=native_info["productionNativeSha256"]:
        report["result"]="native-source-mismatch";save();return 1
    def run(label,cmd):
        print("RUN",label,flush=True)
        with (out/(label+".log")).open("wb") as log:
            p=subprocess.run(cmd,cwd=root,stdout=log,stderr=subprocess.STDOUT)
        after=sources()
        changed=sorted(k for k in before.keys()|after.keys() if before.get(k)!=after.get(k))
        report["commands"].append({"command":list(map(str,cmd)),"exitCode":p.returncode,
                                   "changedSources":changed,"log":label+".log"})
        save()
        print("EXIT",p.returncode,"sourceChanges",len(changed),flush=True)
        if p.returncode or changed:
            report["result"]="failed";save();return False
        return True
    build=["dotnet","build","Tests/Rendering/HudRuntimeHost/HudRuntimeHost.csproj","-c","Release",
           "--artifacts-path",str(out/"artifacts"),"-o",str(out/"bin")]
    if not run("build",build): return 1
    shutil.copy2(physics,out/"bin/LuoNative.dll")
    probe=["dotnet",str(out/"bin/HudRuntimeHost.dll"),str(root/"Games/LUO/LUO.luoproject"),
           str(capture),str(root/"Engine/Shaders"),str(out/"capture")]
    if not run("capture",probe): return 1
    index={p.name:sha(p) for p in sorted((out/"capture").iterdir()) if p.is_file()}
    (out/"capture-index.json").write_text(json.dumps(index,indent=2)+"\n",encoding="utf-8")
    if not run("verify",["python","-B","Tests/Rendering/HudRuntimeHost/Verify.py","--output",str(out),"--source-root",str(root)]):
        return 1
    report["result"]="passed";save()
    return 0

if __name__=="__main__":
    try: sys.exit(main())
    except (OSError,ValueError,KeyError) as e:
        print("HUD runtime probe failed:",e,file=sys.stderr);sys.exit(1)
