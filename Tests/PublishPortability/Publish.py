"""Publish a new preview and record its source and script identities."""

import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]


def sha(path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest().upper()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("destination", type=Path)
    parser.add_argument("evidence", type=Path)
    args = parser.parse_args()
    destination, evidence = args.destination.resolve(), args.evidence.resolve()
    if destination.exists() or evidence.exists():
        raise ValueError("Destination and evidence must be new")
    evidence.mkdir(parents=True)
    script = ROOT / "Publish.ps1"
    script_hash = sha(script)
    command = [shutil.which("pwsh") or "pwsh", "-NoProfile", "-NonInteractive", "-File", str(script),
               "-OutputDirectory", str(destination)]
    steps = []
    status, error = "failed", None
    try:
        with (evidence / "publish.log").open("wb") as log:
            code = subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT, timeout=900).returncode
        steps.append({"name": "publish", "command": command, "exitCode": code})
        if code:
            raise RuntimeError("Publish failed")
        manifest = destination / "package-manifest.json"
        data = json.loads(manifest.read_text(encoding="utf-8-sig"))
        if sha(script) != script_hash or data["publishScriptSha256"] != script_hash:
            raise ValueError("Publish script changed")
        candidates = [p for p in (ROOT / "Out").glob("PublishSource-*-stage.sources.json")
                      if sha(p) == data["sourceSnapshotManifestSha256"]]
        if len(candidates) != 1:
            raise ValueError("Matching source snapshot not found")
        source = candidates[0].with_name(candidates[0].name.removesuffix(".sources.json"))
        verify = [sys.executable, "-B", str(ROOT / "Tools/VerifyPublishSources.py"), str(source)]
        with (evidence / "source-verify.log").open("wb") as log:
            code = subprocess.run(verify, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT, timeout=180).returncode
        steps.append({"name": "source-verify", "command": verify, "exitCode": code})
        if code:
            raise RuntimeError("Source verification failed")
        status = "passed"
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as exception:
        error = repr(exception)
    result = {"status": status, "error": error, "scriptSha256": script_hash, "steps": steps}
    if status == "passed":
        result.update({"packageManifestSha256": sha(manifest), "sourceManifestSha256": sha(candidates[0]),
                       "sourceStage": str(source), "fileCount": len(data["files"])})
    (evidence / "result.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps({"status": status, "error": error}))
    return 0 if status == "passed" else 1


if __name__ == "__main__":
    sys.exit(main())
