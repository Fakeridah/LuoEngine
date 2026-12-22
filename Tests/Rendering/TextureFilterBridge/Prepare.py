"""Prepare and verify a snapshot with both filter proposals applied."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess

ROOT=Path(__file__).resolve().parents[3]
HERE=Path(__file__).resolve().parent
CORE=ROOT/"Tests/Rendering/TextureFiltering/Prepare.py"
PATCH=HERE/"ProposedFilterBridge.patch"
BRIDGE="Apps/Player/RendererBridge.cs"

def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def inputs():
    files=[ROOT/BRIDGE]+[p for p in HERE.rglob("*") if p.is_file() and "__pycache__" not in p.parts]
    return {p.relative_to(ROOT).as_posix():digest(p) for p in sorted(files)}

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action",choices=("prepare","verify"))
    parser.add_argument("output",type=Path)
    args=parser.parse_args()
    out=args.output.resolve()
    out.relative_to(ROOT/"Out")
    manifest=out/"bridge-manifest.json"
    if args.action=="verify":
        subprocess.run(["python","-B",str(CORE),"verify",str(out)],check=True)
        if inputs()!=json.loads(manifest.read_text(encoding="utf-8"))["inputs"]:
            raise ValueError("Bridge inputs changed")
        print("Bridge inputs unchanged")
        return
    before=inputs()
    subprocess.run(["python","-B",str(CORE),"prepare",str(out)],check=True)
    stage=out/"source"
    target=stage/BRIDGE
    target.parent.mkdir(parents=True,exist_ok=True)
    shutil.copyfile(ROOT/BRIDGE,target)
    if digest(target)!=before[BRIDGE]:
        raise ValueError("Bridge copy mismatch")
    subprocess.run(["git","-C",str(stage),"apply","--check","--whitespace=nowarn",str(PATCH)],check=True)
    subprocess.run(["git","-C",str(stage),"apply","--whitespace=nowarn",str(PATCH)],check=True)
    if inputs()!=before:
        raise ValueError("Bridge changed during snapshot")
    manifest.write_text(json.dumps({"inputs":before,"coreManifestSha256":digest(out/"source-manifest.json")},indent=2)+"\n",encoding="utf-8")

if __name__=="__main__":
    main()
