"""Verify host capture provenance and optional scene configuration requirements."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1]/"Capture"))
from CompareCaptures import validate
from VerifyCaptures import read_png

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def source_tree_sha(directory):
    digest=hashlib.sha256()
    files=[p for p in directory.rglob("*.cs")
           if not any(part in ("bin","obj") for part in p.relative_to(directory).parts)]
    for path in sorted(files,key=lambda p:str(p.relative_to(directory))):
        relative=str(path.relative_to(directory)).replace("\\","/")
        digest.update(relative.encode("utf-8")+bytes([0]))
        digest.update(hashlib.sha256(path.read_bytes()).digest())
    return digest.hexdigest()

def require(actual, expected, description):
    if actual!=expected:
        raise ValueError(description+" changed")

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("--capture",type=Path,required=True)
    p.add_argument("--root",type=Path,required=True)
    p.add_argument("--reference",type=Path,required=True,help="Unity reference.json")
    p.add_argument("--export-report",type=Path,required=True)
    p.add_argument("--capture-native",type=Path)
    p.add_argument("--physics-native",type=Path)
    p.add_argument("--game-assembly",type=Path)
    p.add_argument("--strict",action="store_true")
    a=p.parse_args()
    root=a.root.resolve()
    read=lambda path:json.loads(path.read_text(encoding="utf-8-sig"))
    manifest=read(a.capture/"capture.json")
    info=read(a.capture/"host-diagnostics.json")
    reference=read(a.reference)
    scenes=validate(manifest,reference,read(a.export_report))
    require(sha(a.reference),info["referenceSha256"],"Unity reference")
    require(sha(root/"Apps/Player/RendererBridge.cs"),info["bridgeSourceSha256"],"Renderer bridge")
    require(sha(root/"Engine/Managed/Luo.Engine/RenderContracts.cs"),info["contractSourceSha256"],"Render contracts")
    require(sha(root/"Engine/Native/src/renderer.cpp"),info["rendererSourceSha256"],"Native renderer source")
    require(source_tree_sha(root/"Games/LUO"),info["gameSourceTreeSha256"],"Game source tree")
    shaders={p.name:sha(p) for p in (root/"Engine/Shaders").glob("*.hlsl")}
    require(shaders,info["shaders"],"Shaders")
    for arg,key in ((a.capture_native,"captureNativeSha256"),(a.physics_native,"physicsNativeSha256"),
                    (a.game_assembly,"gameAssemblySha256")):
        if arg: require(sha(arg),info[key],str(arg))
    for scene in scenes:
        level=root/"Games/LUO/Levels"/(scene+".json")
        require(sha(level),scenes[scene]["sourceSha256"],scene+" level")
        for view in ("spawn","detail"):
            name=scene+"-"+view+".png"
            image=a.capture/name
            require(sha(image),info["images"].get(name),name)
            read_png(image,manifest["width"],manifest["height"])
    print("Host capture sources and six images verified.")
    if not info["requirementsSatisfied"]:
        print("Scene configuration is incomplete; see host-diagnostics.json.")
        return 3 if a.strict else 0
    print("Scene configuration checks passed. Review image comparisons for bridge mapping.")
    return 0

if __name__=="__main__":
    try:
        raise SystemExit(main())
    except (OSError,ValueError,KeyError,TypeError) as error:
        raise SystemExit("Host capture verification failed: "+str(error))
