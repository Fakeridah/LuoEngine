"""Prepare and verify the synthetic scene-to-renderer filter chain."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess

ROOT=Path(__file__).resolve().parents[3]
HERE=Path(__file__).resolve().parent
BRIDGE=ROOT/"Tests/Rendering/TextureFilterBridge/Prepare.py"
PATCH=HERE/"../TextureFilterBridge/ProposedFilterSceneMapping.patch"
SCENE="Games/LUO/Gameplay/SceneLighting.cs"

def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def inputs():
    paths=[ROOT/SCENE]+[p for p in HERE.rglob("*") if p.is_file() and "__pycache__" not in p.parts]
    return {p.relative_to(ROOT).as_posix():digest(p) for p in sorted(paths)}

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action",choices=("prepare","verify"))
    parser.add_argument("output",type=Path)
    args=parser.parse_args()
    out=args.output.resolve()
    out.relative_to(ROOT/"Out")
    manifest=out/"scene-manifest.json"
    if args.action=="verify":
        subprocess.run(["python","-B",str(BRIDGE),"verify",str(out)],check=True)
        if inputs()!=json.loads(manifest.read_text(encoding="utf-8"))["inputs"]:
            raise ValueError("Scene inputs changed")
        print("Scene inputs unchanged")
        return
    before=inputs()
    subprocess.run(["python","-B",str(BRIDGE),"prepare",str(out)],check=True)
    stage=out/"source"
    target=stage/SCENE
    target.parent.mkdir(parents=True,exist_ok=True)
    shutil.copyfile(ROOT/SCENE,target)
    if digest(target)!=before[SCENE]:
        raise ValueError("Scene copy mismatch")
    subprocess.run(["git","-C",str(stage),"apply","--check","--whitespace=nowarn",str(PATCH.resolve())],check=True)
    subprocess.run(["git","-C",str(stage),"apply","--whitespace=nowarn",str(PATCH.resolve())],check=True)
    if inputs()!=before:
        raise ValueError("Scene inputs changed during preparation")
    manifest.write_text(json.dumps({"inputs":before,"bridgeManifestSha256":digest(out/"bridge-manifest.json")},indent=2)+"\n",encoding="utf-8")

if __name__=="__main__":
    main()
