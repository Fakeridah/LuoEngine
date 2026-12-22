"""Prepare or verify a rendering-only snapshot for the filter candidate."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess

ROOT=Path(__file__).resolve().parents[3]
HERE=Path(__file__).resolve().parent
DIRECTORIES=("Engine/Native","Engine/ThirdParty/SMAA","Engine/Managed/Luo.Engine",
             "Engine/Managed/Luo.Rendering","Engine/Shaders")
CAPTURE="Tests/Rendering/CaptureNative.cpp"
PATCH=HERE/"ProposedTextureFiltering.patch"

def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def inputs():
    paths=[ROOT/CAPTURE]
    for directory in DIRECTORIES:
        paths.extend(p for p in (ROOT/directory).rglob("*") if p.is_file()
                     and not {"bin","obj",".vs"}.intersection(p.relative_to(ROOT).parts))
    paths.extend(p for p in HERE.rglob("*") if p.is_file() and "__pycache__" not in p.parts)
    return {p.relative_to(ROOT).as_posix():digest(p) for p in sorted(set(paths))}

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action",choices=("prepare","verify"))
    parser.add_argument("output",type=Path)
    args=parser.parse_args()
    out=args.output.resolve()
    out.relative_to(ROOT/"Out")
    manifest=out/"source-manifest.json"
    if args.action=="verify":
        if inputs()!=json.loads(manifest.read_text(encoding="utf-8"))["inputs"]:
            raise ValueError("Source inputs changed")
        print("Source inputs unchanged")
        return
    out.mkdir(parents=True,exist_ok=False)
    stage=out/"source"
    before=inputs()
    for name,value in before.items():
        if name.startswith("Tests/") and name!=CAPTURE:
            continue
        target=stage/name
        target.parent.mkdir(parents=True,exist_ok=True)
        shutil.copyfile(ROOT/name,target)
        if digest(target)!=value:
            raise ValueError("Copy mismatch: "+name)
    if inputs()!=before:
        raise ValueError("Source changed during snapshot")
    subprocess.run(["git","-C",str(stage),"apply","--check","--whitespace=nowarn",str(PATCH)],check=True)
    subprocess.run(["git","-C",str(stage),"apply","--whitespace=nowarn",str(PATCH)],check=True)
    manifest.write_text(json.dumps({"inputs":before,"patchSha256":digest(PATCH)},indent=2)+"\n",encoding="utf-8")
    print(stage)

if __name__=="__main__":
    main()
