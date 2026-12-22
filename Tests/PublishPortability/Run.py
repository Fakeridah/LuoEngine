"""Verify a release from a separate Unicode path with Windows PowerShell and PowerShell 7."""

from pathlib import Path
import argparse
import hashlib
import json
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
    parser.add_argument("package", type=Path)
    parser.add_argument("evidence", type=Path)
    args = parser.parse_args()
    package, evidence = args.package.resolve(), args.evidence.resolve()
    if evidence.exists():
        raise ValueError("Evidence directory must be new")
    if evidence == package or package in evidence.parents:
        raise ValueError("Evidence directory must be outside the package")
    evidence.mkdir(parents=True)
    script = ROOT / "Publish.ps1"
    manifest = package / "package-manifest.json"
    before = {"script": sha(script), "manifest": sha(manifest)}
    relocated = evidence / "独立发布 空格"
    shutil.copytree(package, relocated)
    checks = []
    for shell in ("powershell", "pwsh"):
        executable = shutil.which(shell)
        if not executable:
            checks.append({"shell": shell, "error": "Executable not found"})
            continue
        command = [executable, "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass",
                   "-File", str(script), "-VerifyOnly", "-OutputDirectory", str(relocated)]
        try:
            with (evidence / (shell + ".log")).open("wb") as log:
                code = subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT,
                                      timeout=300).returncode
            checks.append({"shell": shell, "command": command, "exitCode": code})
        except subprocess.TimeoutExpired:
            checks.append({"shell": shell, "command": command, "error": "Timed out"})
    after = {"script": sha(script), "manifest": sha(manifest)}
    copied_manifest = sha(relocated / "package-manifest.json")
    passed = (all(check.get("exitCode") == 0 for check in checks) and before == after
              and copied_manifest == before["manifest"])
    result = {"passed": passed, "before": before, "after": after,
              "relocatedManifest": copied_manifest, "checks": checks}
    (evidence / "result.json").write_text(json.dumps(result, indent=2, ensure_ascii=False), encoding="utf-8")
    print(json.dumps({"passed": passed, "checks": checks}, ensure_ascii=True))
    return 0 if passed else 1


if __name__ == "__main__":
    sys.exit(main())
