"""Copy the current production sources without applying any proposal patches."""
from pathlib import Path
import argparse
import hashlib
import json
import shutil
import sys
import Prepare

ROOT = Prepare.ROOT
OUT = ROOT / "Out"
TOOLS = [
    "Tests/Rendering/CombinedParity/Prepare.py",
    "Tests/Rendering/CombinedParity/PrepareProduction.py",
    "Tests/Rendering/CombinedParity/RunProduction.ps1",
    "Tests/Rendering/CombinedParity/RunVisual.ps1",
    "Tests/Rendering/CombinedParity/RunMediaClock.ps1",
    "Tests/Rendering/CombinedParity/VerifyEvidence.py",
    "Tests/Rendering/CombinedParity/AuditProduction.py",
    "Tests/Rendering/CombinedParity/ProductionExpected-2026-12-20-r01.json",
    "Tests/Rendering/HostCapture/VerifyHostCapture.py",
    "Tests/Rendering/HostCapture/VerifyHostParity.py",
    "Tests/Rendering/HostCapture/CompareProductionTest1.py",
    "Tests/Rendering/PortalHost/VerifyPortalHost.py",
    "Tests/Rendering/Capture/CompareCaptures.py",
    "Tests/Rendering/Capture/test_compare_captures.py",
    "Tests/Rendering/Capture/VerifyCaptures.py",
    "Tests/Rendering/ParticleHost/RunParticles.ps1",
    "Tests/Rendering/AnisotropyHost/RunAnisotropy.ps1",
    "Tests/Rendering/AnisotropyHost/VerifyAnisotropy.py",
    "Tests/Rendering/AnisotropyHost/RunAnisotropyBridge.ps1",
    "Tests/Rendering/ShadowHost/RunShadowBridge.ps1",
    "Tests/Rendering/ScaleHost/RunScaleBridge.ps1",
    "Tests/Rendering/SmaaHost/RunSmaaBridge.ps1",
    "Tests/Rendering/SmaaHost/VerifySmaaEvidence.py",
    "Tests/Rendering/TemporalHost/RunTemporalBridge.ps1",
    "Tests/Rendering/TemporalHost/VerifyTemporalEvidence.py",
    "Tests/Rendering/DeferredHost/RunDeferredParity.ps1",
    "Tests/Rendering/DeferredHost/VerifyDeferredParity.py",
    "Tests/Rendering/TemporalUpscaleHost/RunTemporalUpscale.ps1",
    "Tests/Rendering/TemporalUpscaleHost/VerifyTemporalUpscale.py",
    "Tests/Rendering/DeferredSceneHost/RunDeferredScene.ps1",
    "Tests/Rendering/DeferredSceneHost/VerifyDeferredScene.py",
    "Tools/RebindVisualReference.py",
    "Tests/Rendering/CombinedParity/ProposedTemporalUpscaleContract.patch",
    "Tests/Rendering/CombinedParity/ProposedTaaContract.patch",
    "Tests/Rendering/CombinedParity/ProposedSmaaContract.patch",
    "Tests/Rendering/CombinedParity/ProposedSmaaNativeDependencies.patch",
    "Tests/Rendering/ParticleSimulation/RunParticleBridge.ps1",
    "Tests/Rendering/ParticleSimulation/VerifyParticleEvidence.py",
    "Tests/Rendering/CombinedParity/ProposedParticleSimulationBuild.patch",
    "Tests/Rendering/CombinedParity/ProposedProductionParticleContract.patch",
    "Tests/Rendering/CombinedParity/ProposedProductionScaleContract.patch",
    "Tests/Rendering/CombinedParity/ProposedProductionShadowContract.patch",
    "Tests/Rendering/ParticleHost/VerifyParticles.py",
    "Tests/Rendering/ProductionMenuProbe/RunProductionMenuProbe.ps1",
    "Tests/Rendering/ProductionMenuProbe/VerifyProductionMenuProbe.py",
]

# These checks are part of Build.ps1's production GPU acceptance.
PRODUCTION_TESTS = [
    "Tests/Rendering/SpriteSliceHost/Luo.Rendering.SpriteSliceHost.csproj",
    "Tests/Rendering/SpriteSliceHost/Program.cs",
    "Tests/Rendering/SpriteSliceHost/UnityBackground.json",
    "Tests/Rendering/ParticleHost/Luo.Rendering.ParticleHost.csproj",
    "Tests/Rendering/ParticleHost/Program.cs",
    "Tests/Rendering/AnisotropyHost/Luo.Rendering.AnisotropyHost.csproj",
    "Tests/Rendering/AnisotropyHost/Program.cs",
    "Tests/Rendering/AnisotropyHost/BridgeProbe.cs.template",
    "Tests/Rendering/ShadowHost/BridgeProbe.cs.template",
    "Tests/Rendering/ScaleHost/BridgeProbe.cs.template",
    "Tests/Rendering/SmaaHost/BridgeProbe.cs.template",
    "Tests/Rendering/TemporalHost/BridgeProbe.cs.template",
    "Tests/Rendering/DeferredParity.cpp",
    "Tests/Rendering/TemporalUpscaleParity.cpp",
    "Tests/Rendering/TemporalUpscaleHost/BridgeProbe.cs.template",
    "Tests/Rendering/ParticleSimulation/BridgeProbe.cs.template",
    "Tests/Rendering/ParticleSimulation/Luo.ParticleSimulation.Tests.csproj",
    "Tests/Rendering/ParticleSimulation/Program.cs",
    "Tests/Rendering/ProductionMenuProbe/Luo.Rendering.ProductionMenuProbe.csproj",
    "Tests/Rendering/ProductionMenuProbe/Program.cs",
]

def sha(path):
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(block)
    return h.hexdigest()

def sources():
    paths = {ROOT / name for name in Prepare.FILES + PRODUCTION_TESTS}
    paths.update(Prepare.gameplay_files())
    for name in Prepare.DIRECTORIES:
        base = ROOT / name
        if not base.is_dir():
            raise ValueError("Missing source directory: " + name)
        paths.update(p for p in base.rglob("*") if p.is_file()
                     and not Prepare.IGNORED.intersection(p.relative_to(base).parts))
    return {p.relative_to(ROOT).as_posix(): sha(p) for p in sorted(paths)}

def tools():
    paths = {ROOT / name for name in TOOLS}
    reference = ROOT / "Tests/Rendering/Captures/UnityFormalFxaa-2026-12-20/Reference"
    if not reference.is_dir():
        raise ValueError("Missing strict image reference")
    paths.update(p for p in reference.rglob("*") if p.is_file())
    baseline = ROOT / "Tests/Rendering/Captures/RenderHostProposed-2026-12-20-r01/host"
    for scene in "ABC":
        for view in ("spawn", "detail"):
            paths.add(baseline / f"Test_{scene}-{view}.png")
    return {p.relative_to(ROOT).as_posix(): sha(p) for p in sorted(paths)}

def stage_files(stage):
    result = {}
    for base in stage.iterdir():
        if base.name in Prepare.IGNORED or base.name == "Out":
            continue
        if base.is_file():
            result[base.relative_to(stage).as_posix()] = sha(base)
        elif base.is_dir():
            for p in base.rglob("*"):
                if p.is_file() and not Prepare.IGNORED.intersection(p.relative_to(stage).parts):
                    result[p.relative_to(stage).as_posix()] = sha(p)
    return result

def manifest_path(stage):
    return stage.with_name(stage.name + ".sources.json")

def require_equal(actual, expected, label):
    changed = [name for name in sorted(actual.keys() | expected.keys()) if actual.get(name) != expected.get(name)]
    if changed:
        raise ValueError(label + " changed: " + ", ".join(changed[:20]))

def snapshot(stage):
    stage = stage.resolve()
    manifest = manifest_path(stage)
    if stage.parent != OUT.resolve() or stage.exists() or manifest.exists():
        raise ValueError("Stage and manifest must be new paths directly under Out")
    initial = sources()
    helpers = tools()
    stage.mkdir()
    for name in initial:
        target = stage / name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(ROOT / name, target)
    require_equal(stage_files(stage), initial, "Copied source")
    require_equal(sources(), initial, "Production source during copy")
    require_equal(tools(), helpers, "Verification tools during copy")
    with manifest.open("x", encoding="utf-8") as stream:
        json.dump({"sourceRoot": str(ROOT), "files": initial, "tools": helpers}, stream, indent=2, ensure_ascii=False)
        stream.write("\n")
    print("Production snapshot:", stage, "files:", len(initial), "no patches applied")

def verify(stage, check_current):
    stage = stage.resolve()
    data = json.loads(manifest_path(stage).read_text(encoding="utf-8-sig"))
    require_equal(stage_files(stage), data["files"], "Stage source")
    if check_current:
        require_equal(sources(), data["files"], "Current production source")
        require_equal(tools(), data["tools"], "Current verification tools")
    print("Production snapshot verified:", stage, "files:", len(data["files"]))

def main():
    parser = argparse.ArgumentParser()
    sub = parser.add_subparsers(dest="command", required=True)
    make = sub.add_parser("snapshot")
    make.add_argument("stage", type=Path)
    check = sub.add_parser("verify")
    check.add_argument("stage", type=Path)
    check.add_argument("--check-current", action="store_true")
    args = parser.parse_args()
    if args.command == "snapshot":
        snapshot(args.stage)
    else:
        verify(args.stage, args.check_current)

if __name__ == "__main__":
    main()
