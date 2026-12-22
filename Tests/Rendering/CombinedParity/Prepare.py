from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[3]
PATCHES = [
    "Tests/Rendering/BridgeParity/ProposedIntegration.patch",
    "Tests/Rendering/BridgeParity/ProposedVideoSurfaceIntegration.patch",
    "Tests/Rendering/BridgeParity/ProposedTransparentSpecularBuild.patch",
    "Tests/Rendering/BridgeParity/ProposedGameRenderConfiguration.patch",
    "Tests/Gameplay/BridgeParity/ProposedTest1Game.patch",
    "Tests/Rendering/BridgeParity/ProposedTransparentSpecularGame.patch",
    "Tests/Rendering/BridgeParity/ProposedTest1Environment.patch",
    "Tests/Rendering/CombinedParity/ProposedHeldInput.patch",
    "Tests/Gameplay/BridgeParity/ProposedPlayerControls.patch",
    "Tests/Gameplay/BridgeParity/ProposedDisplayContract.patch",
    "Tests/Gameplay/BridgeParity/ProposedDisplayGame.patch",
    "Tests/Gameplay/BridgeParity/ProposedTest1UnscaledClock.patch",
    "Tests/Rendering/BridgeParity/ProposedNonBlockingVideoIntegration.patch",
    "Tests/Rendering/BridgeParity/ProposedNonBlockingVideoGameAfterClock.patch",
    "Tests/Gameplay/BridgeParity/ProposedWheelInput.patch",
    "Tests/Gameplay/BridgeParity/ProposedPausedInput.patch",
    "Tests/Rendering/CombinedParity/ProposedTest1PauseInput.patch",
    "Tests/Gameplay/BridgeParity/ProposedLoadRecovery.patch",
    "Tests/Rendering/CombinedParity/ProposedAudioClockIntegration.patch",
    "Tests/Rendering/CombinedParity/ProposedTest1AudioClock.patch",
]
DIRECTORIES = [
    "Engine/Native/include", "Engine/Native/src", "Engine/Managed", "Engine/ThirdParty/SMAA",
    "Engine/Shaders", "Engine/Assets/Skies", "Apps/Player", "Games/LUO",
    "ThirdParty/JoltPhysics-5.7.0", "Tests/Physics", "Tests/Runtime", "Tests/Audio",
    "Tests/WindowHost", "Tests/WindowInputProbe", "Tests/ClipboardHost", "Tests/AudioFailureHost", "Tests/FirstLevelAudit", "Tests/FirstLevelHost", "Tests/FrameCaptureHost",
    "Tests/Gameplay/BridgeParity", "Tests/Rendering/BridgeParity",
    "Tests/Rendering/HostCapture", "Tests/Rendering/PortalHost",
    "Tests/Rendering/VideoBridgeParity", "Tests/Rendering/Managed", "Tests/Rendering/MediaClockHost",
]
FILES = [
    "Tests/MediaFoundationLoader/LoaderTests.cpp",
    "CMakeLists.txt", "Build.ps1", "Tests/Rendering/CMakeLists.txt",
    "Tests/Rendering/RenderingTests.cpp", "Tests/Rendering/CaptureNative.cpp",
    "Tests/Rendering/VideoTexture/VideoFixture.cpp",
]
SUPPORT = [
    "Tests/Rendering/CombinedParity/Prepare.py",
    "Tests/Rendering/CombinedParity/RunVisual.ps1",
    "Tests/Rendering/CombinedParity/RunMediaClock.ps1",
    "Tests/Rendering/CombinedParity/VerifyEvidence.py",
    "Tests/Rendering/CombinedParity/ProposedHeldInput.patch",
    "Tests/Rendering/CombinedParity/ProposedPausedInputDispatch.patch",
    "Tests/Rendering/CombinedParity/ProposedTest1PauseInput.patch",
    "Tests/Rendering/CombinedParity/ProposedAudioClockIntegration.patch",
    "Tests/Rendering/CombinedParity/ProposedTest1AudioClock.patch",
]
IGNORED = {"bin", "obj", "__pycache__", ".git", ".vs"}

def gameplay_files():
    return [p for p in (ROOT / "Tests/Gameplay").iterdir()
            if p.is_file() and p.suffix in (".cs", ".csproj", ".template", ".py")]

def source_files():
    paths = {ROOT / name for name in FILES + SUPPORT}
    paths.update(gameplay_files())
    for name in DIRECTORIES:
        base = ROOT / name
        paths.update(p for p in base.rglob("*")
                     if p.is_file() and not IGNORED.intersection(p.relative_to(base).parts))
    return sorted(paths, key=lambda p: p.relative_to(ROOT).as_posix())

def prepare(stage):
    out = (ROOT / "Out").resolve()
    stage = stage.resolve()
    if stage.parent != out or stage.exists():
        raise ValueError("Stage must be a new directory directly under Out")
    stage.mkdir()
    ignore = shutil.ignore_patterns(*IGNORED)
    for name in DIRECTORIES:
        shutil.copytree(ROOT / name, stage / name, ignore=ignore)
    for name in FILES:
        dest = stage / name
        dest.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(ROOT / name, dest)
    for src in gameplay_files():
        shutil.copy2(src, stage / "Tests/Gameplay" / src.name)
    for patch in PATCHES:
        command = ["git", "-C", str(stage), "apply"]
        options = []
        check = subprocess.run(command + ["--check", str(ROOT / patch)], capture_output=True)
        if check.returncode:
            options = ["--ignore-space-change"]
            subprocess.run(command + options + ["--check", str(ROOT / patch)], check=True)
            print("Using whitespace-tolerant check for", patch, flush=True)
        subprocess.run(command + options + [str(ROOT / patch)], check=True)
        print("Applied", patch, flush=True)
    print("Prepared", stage, flush=True)

if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Usage: Prepare.py <new directory directly under Out>")
    prepare(Path(sys.argv[1]))

