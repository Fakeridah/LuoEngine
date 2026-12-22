"""Verify a relocated Windows package with a restricted process environment."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys


def sha(path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest().upper()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("package", type=Path)
    parser.add_argument("evidence", type=Path)
    args = parser.parse_args()
    package, out = args.package.resolve(), args.evidence.resolve()
    # The Windows .NET host trace can replace non-ASCII path characters.
    # Require an unambiguous package path for the trace comparison.
    str(package).encode("ascii")
    if out.exists() or out == package or package in out.parents:
        raise ValueError("Evidence must be new and outside the package")
    out.mkdir(parents=True)
    work = out / "work"
    work.mkdir()
    (work / "temp").mkdir()
    (work / "profile").mkdir()
    manifest = package / "package-manifest.json"
    before = sha(manifest)
    result = {"status": "failed", "manifestSha256": before,
              "testSourceSha256": sha(Path(__file__).resolve())}
    try:
        data = json.loads(manifest.read_text(encoding="utf-8-sig"))
        entries = {item["path"]: item["sha256"].upper() for item in data["files"]}
        names = ["LuoPlayer.exe", "hostfxr.dll", "hostpolicy.dll",
                 "coreclr.dll", "System.Private.CoreLib.dll"]
        files = {name: sha(package / name) for name in names}
        if any(files[name] != entries[name] for name in names):
            raise ValueError("Runtime file differs from the package manifest")
        windows = os.environ["SystemRoot"]
        env = {
            "SystemRoot": windows,
            "WINDIR": windows,
            "SystemDrive": Path(windows).drive,
            "ComSpec": str(Path(windows) / "System32/cmd.exe"),
            "PATH": str(Path(windows) / "System32"),
            "PATHEXT": ".COM;.EXE;.BAT;.CMD",
            "TEMP": str(work / "temp"),
            "TMP": str(work / "temp"),
            "USERPROFILE": str(work / "profile"),
            "DOTNET_ROOT": str(work / "missing-dotnet"),
            "COREHOST_TRACE": "1",
            "COREHOST_TRACEFILE": str(out / "host-trace.log"),
        }
        command = [str(package / "LuoPlayer.exe"), "--verify", "--project",
                   str(package / "Games/LUO/LUO.luoproject")]
        with (out / "player.log").open("wb") as log:
            code = subprocess.run(command, cwd=work, env=env, stdout=log,
                                  stderr=subprocess.STDOUT, timeout=120).returncode
        trace = (out / "host-trace.log").read_text(encoding="utf-8-sig", errors="replace")
        result.update({"exitCode": code, "runtimeFiles": files,
                       "packageCoreClrInTrace": ("CoreCLR path = '" + str(package / "coreclr.dll") + "'").casefold() in trace.casefold(),
                       "packageHostFxrInTrace": ("Resolved fxr [" + str(package / "hostfxr.dll") + "]").casefold() in trace.casefold(),
                       "traceSha256": sha(out / "host-trace.log"),
                       "pathRestrictedToSystem32": True, "dotnetRootExists": (work / "missing-dotnet").exists()})
        if code or result["dotnetRootExists"] or not result["packageCoreClrInTrace"] or not result["packageHostFxrInTrace"]:
            raise RuntimeError("The player did not load the package-local runtime")
        if sha(manifest) != before or any(sha(package / n) != files[n] for n in names):
            raise ValueError("Package changed during verification")
        result["status"] = "passed"
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as exception:
        result["error"] = repr(exception)
    (out / "result.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps(result))
    return 0 if result["status"] == "passed" else 1


if __name__ == "__main__":
    sys.exit(main())
