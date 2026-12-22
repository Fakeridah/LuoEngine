"""Verify the sealed decoder output against the published PNG files."""
import argparse
import json
from pathlib import Path
import subprocess
import sys
import Analyze as A

EVIDENCE = A.ROOT / "Out/FirstLevelNormalDecodeEvidenceR33-20261221-01"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    output = args.output.resolve()
    output.relative_to(A.ROOT / "Out")
    manifest = A.load(EVIDENCE / "manifest.json")["files"]
    for name, digest in manifest.items():
        if A.sha(A.ROOT / name) != digest:
            raise ValueError("Evidence changed: " + name)
    report = A.load(EVIDENCE / "results.json")
    checked = []
    for i, entry in enumerate(report["textures"]):
        png = A.PACKAGE / "Games/LUO" / entry["texture"]
        raw = EVIDENCE / ("texture-%d.rgba" % i)
        if A.sha(png) != entry["sha256"] or A.sha(raw) != entry["decodedSha256"]:
            raise ValueError("Texture input changed")
        w, h, expected = A.read_rgba(png)
        if (w, h) != (entry["width"], entry["height"]) or raw.read_bytes() != expected:
            raise ValueError("Decoded RGBA differs: " + entry["texture"])
        checked.append({"texture": entry["texture"], "pixels": w*h, "rgbaSha256": A.sha(raw)})
    output.mkdir(parents=True, exist_ok=False)
    command = [sys.executable, "-B", "-m", "unittest", "discover", "-s", str(Path(__file__).parent),
               "-p", "Test*.py", "-v"]
    run = subprocess.run(command, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    (output / "tests.log").write_bytes(run.stdout)
    if run.returncode:
        raise RuntimeError("Unit tests failed")
    result = {"evidenceManifestSha256": A.sha(EVIDENCE/"manifest.json"), "textures": checked,
              "testCommand": command, "testExitCode": run.returncode}
    (output / "results.json").write_text(json.dumps(result, indent=2)+"\n", encoding="utf-8")
    files = [*output.iterdir(), *Path(__file__).parent.glob("*.py"), Path(__file__).parent/"README.md"]
    sealed = {"files": {p.relative_to(A.ROOT).as_posix(): A.sha(p) for p in files}}
    (output/"manifest.json").write_text(json.dumps(sealed, indent=2)+"\n", encoding="utf-8")
    print("Verified", len(checked), "textures. Manifest", A.sha(output/"manifest.json"))


if __name__ == "__main__":
    main()
