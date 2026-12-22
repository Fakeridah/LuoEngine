"""Check process audio output using the previously sealed loopback probe."""

import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
ARCHIVE = ROOT / "Out/AudioR21Evidence-20261221-01"
PROBE = ROOT / "Out/AudioR19Evidence-d900db84447f450989d231430d86da9c/source"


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
    package, out = (p.resolve() for p in (args.package, args.evidence))
    if out.exists() or out == package or package in out.parents:
        raise ValueError("Evidence must be new and outside the package")
    out.mkdir(parents=True)
    status, error, code = "failed", None, None
    try:
        hashes = json.loads((ARCHIVE / "batch.json").read_text(encoding="utf-8-sig"))["probeSourceHashes"]
        for name, digest in hashes.items():
            original, copied = PROBE / name, out / "source" / name
            if sha(original) != digest:
                raise ValueError("Probe source changed: " + name)
            copied.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(original, copied)
        manifest = package / "package-manifest.json"
        manifest_hash = sha(manifest)
        entries = {f["path"]: f["sha256"].upper() for f in json.loads(manifest.read_text(encoding="utf-8-sig"))["files"]}
        names = ("Luo.Engine.dll", "Luo.Audio.dll", "LuoNative.dll")
        if any(sha(package / name) != entries[name] for name in names):
            raise ValueError("Package library mismatch")
        command = ["pwsh", "-NoProfile", "-NonInteractive", "-File", str(out / "source/Run.ps1"),
                   "-Package", str(package), "-OutputDirectory", str(out / "audio")]
        with (out / "run.log").open("wb") as log:
            code = subprocess.run(command, cwd=out, stdout=log, stderr=subprocess.STDOUT, timeout=180).returncode
        if code:
            raise RuntimeError("Loopback probe failed")
        if sha(manifest) != manifest_hash or any(sha(package / name) != entries[name] for name in names):
            raise ValueError("Package changed")
        if any(sha(out / "source" / name) != digest for name, digest in hashes.items()):
            raise ValueError("Copied probe changed")
        status = "passed"
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as exception:
        error = repr(exception)
    result = {"status": status, "exitCode": code, "error": error, "physicalListeningConfirmed": False,
              "limitations": ["A 750 ms low-level test tone was sent to the process audio stream"]}
    (out / "result.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps(result))
    return 0 if status == "passed" else 1


if __name__ == "__main__":
    sys.exit(main())
