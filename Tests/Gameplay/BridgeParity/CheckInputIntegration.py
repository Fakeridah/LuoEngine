"""Check proposed input changes in a disposable copy of the engine.

Run from any directory with Python, Git and the .NET 8 SDK installed.
Use --native to include Jolt tests from Out/native/Release.
Use --load-recovery to also check the level-load recovery proposal.
No source files in the engine are modified.
"""

from pathlib import Path
import argparse
import os
import shutil
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[3]
PATCHES = [
    "Tests/Rendering/CombinedParity/ProposedHeldInput.patch",
    "Tests/Gameplay/BridgeParity/ProposedPlayerControls.patch",
    "Tests/Gameplay/BridgeParity/ProposedWheelInput.patch",
    "Tests/Gameplay/BridgeParity/ProposedPausedInput.patch",
]
DIRECTORIES = ["Engine/Managed", "Apps/Player", "Games/LUO", "Tests/Gameplay"]
IGNORE = shutil.ignore_patterns("bin", "obj", "__pycache__", ".git", ".vs")


def run(command, cwd, env=None):
    result = subprocess.run(command, cwd=cwd, env=env, capture_output=True,
                            encoding="utf-8", errors="replace")
    if result.returncode:
        print(result.stdout)
        print(result.stderr)
        raise SystemExit(result.returncode)
    return result.stdout


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=ROOT, help="LuoEngine source root")
    parser.add_argument("--native", action="store_true", help="also run Jolt tests")
    parser.add_argument("--load-recovery", action="store_true", help="also check level-load recovery")
    args = parser.parse_args()
    root = args.root.resolve()
    native = root / "Out/native/Release"
    if args.native and not (native / "LuoNative.dll").is_file():
        raise SystemExit("Build LuoNative in Out/native/Release before using --native.")

    with tempfile.TemporaryDirectory(prefix="luo-input-parity-") as temporary:
        stage = Path(temporary).resolve()
        assert stage.parent == Path(tempfile.gettempdir()).resolve()
        assert stage.name.startswith("luo-input-parity-")
        for directory in DIRECTORIES:
            shutil.copytree(root / directory, stage / directory, ignore=IGNORE)
        patches = PATCHES + (["Tests/Gameplay/BridgeParity/ProposedLoadRecovery.patch"] if args.load_recovery else [])
        for patch in patches:
            # Proposals and source files can use different Windows line endings.
            command = ["git", "apply", "--ignore-space-change"]
            run(command + ["--check", str(root / patch)], stage)
            run(command + [str(root / patch)], stage)
            print("Applied", patch, flush=True)

        env = os.environ.copy()
        if args.native:
            env["LUO_NATIVE_DIR"] = str(native)
            env["PATH"] = str(native) + os.pathsep + env.get("PATH", "")
        command = ["dotnet", "run", "--project",
                   str(stage / "Tests/Gameplay/Luo.Gameplay.Tests.csproj"),
                   "-c", "Release", "--"]
        if args.native:
            command.append("--native")
        output = run(command, stage, env)
        summary = next((line.strip() for line in reversed(output.splitlines())
                        if " passed, " in line and " failed" in line), None)
        if summary is None:
            raise SystemExit("Gameplay test summary missing.")
        print(summary, flush=True)
        run(["dotnet", "build", str(stage / "Apps/Player/LuoPlayer.csproj"),
             "-c", "Release", "--nologo"], stage, env)
        print("Player Release build passed.", flush=True)


if __name__ == "__main__":
    main()
