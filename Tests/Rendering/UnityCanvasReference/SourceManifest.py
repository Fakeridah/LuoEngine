"""Record or verify the inputs used by the native canvas comparison."""
import argparse
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
HERE = Path(__file__).resolve().parent
TREES = ("Engine/Native", "Engine/Shaders", "Engine/Managed/Luo.Engine",
         "Engine/Managed/Luo.Rendering", "Tests/Rendering/UnityCanvasReference")
FILES = ("Apps/Player/RendererBridge.cs", "Games/LUO/Content/UI/UnityBackground.png",
         "Tests/Rendering/SpriteSliceHost/UnityBackground.json", "Tests/Rendering/Capture/CompareCaptures.py")


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def current():
    paths = {ROOT / name for name in FILES}
    for tree in TREES:
        paths.update(p for p in (ROOT / tree).rglob("*") if p.is_file()
                     and not any(part in ("bin", "obj", "__pycache__") or part.startswith("Evidence-")
                                 for part in p.relative_to(ROOT).parts))
    return {p.relative_to(ROOT).as_posix():digest(p) for p in sorted(paths)}


def main():
    parser=argparse.ArgumentParser()
    group=parser.add_mutually_exclusive_group(required=True)
    group.add_argument("--write",type=Path)
    group.add_argument("--check",type=Path)
    args=parser.parse_args()
    actual=current()
    if args.write:
        args.write.write_text(json.dumps(actual,indent=2)+"\n",encoding="utf-8")
        return 0
    expected=json.loads(args.check.read_text(encoding="utf-8-sig"))
    errors=[name for name in sorted(set(expected)|set(actual)) if expected.get(name)!=actual.get(name)]
    if errors:
        print("Changed inputs:\n"+"\n".join(errors))
        return 1
    print(f"Verified {len(actual)} source inputs.")
    return 0


if __name__=="__main__":
    raise SystemExit(main())
