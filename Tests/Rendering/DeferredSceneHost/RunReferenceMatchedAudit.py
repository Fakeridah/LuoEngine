"""Verify Deferred scenes against references with their recorded sample settings."""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[3]


def sha(path):
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest().upper()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--registration", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--unity-root", type=Path, required=True)
    args = parser.parse_args()
    registration = args.registration.resolve()
    r = load(registration)
    out = args.output.resolve()
    out.mkdir(parents=True, exist_ok=False)
    report = {"passed": False, "visualAcceptance": "not assessed", "steps": [],
              "registrationSha256": sha(registration), "toolSha256": sha(Path(__file__))}

    def check():
        for name, expected in {**r["inputs"], **r["tools"]}.items():
            if sha(ROOT / name) != expected:
                raise ValueError("Registered input changed: " + name)
        release = ROOT / r["release"]
        for name, expected in load(release / "manifest.json")["files"].items():
            if sha(ROOT / name) != expected.upper():
                raise ValueError("Sealed input changed: " + name)
        return release

    def run(name, command):
        command = [str(x) for x in command]
        with (out / (name + ".log")).open("wb") as log:
            code = subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT).returncode
        report["steps"].append({"name": name, "arguments": command, "exitCode": code})
        return code

    try:
        release = check()
        stage = ROOT / r["stage"]
        package = ROOT / r["package"]
        history = ROOT / r["history"]
        source_sha = sha(Path(str(stage) + ".sources.json"))
        package_sha = sha(package / "package-manifest.json")
        release_sha = sha(release / "manifest.json")
        history_sha = sha(history / "manifest.json")
        host_out = out / "host"
        host_code = run("host", [sys.executable, "-B", ROOT / "Tests/Rendering/DeferredHost/RunPublishedHostAudit.py",
            "--stage", stage, "--package", package, "--fixed", release / "fixed/images",
            "--fixed-manifest", release / "manifest.json", "--reference-report", ROOT / r["hostReference"],
            "--manifest-sha", package_sha, "--output", host_out])
        host = load(host_out / "run.json")
        if (not host.get("hostPassed") or not host.get("sourceAfterPassed")
                or not host.get("comparisonInputsStable") or host.get("error")
                or host_code != (0 if host.get("scenePassed") else 1)):
            raise ValueError("Named host audit failed")
        report["legacyDefaultComparisonPassed"] = host["scenePassed"]
        report["legacyDefaultMetrics"] = host["sceneMetrics"]

        controlled = out / "controlled"
        code = run("controlled", [sys.executable, "-B", ROOT / "Tests/Rendering/DeferredSceneHost/RunControlledPublished.py",
            "--stage", stage, "--package", package, "--release-audit", release, "--historical-audit", history,
            "--source-sha", source_sha, "--package-sha", package_sha,
            "--release-manifest-sha", release_sha, "--historical-manifest-sha", history_sha, "--output", controlled])
        matched = load(controlled / "run.json")
        if code or not matched["passed"] or set(matched["samples"].values()) != {2}:
            raise ValueError("Matched historical scene audit failed")
        report["historicalSamples"] = matched["samples"]
        report["historicalMatches"] = matched["matchesR17"]

        unity_out = out / "unity"
        code = run("unity", [sys.executable, "-B", ROOT / "Tests/Rendering/Capture/CompareCaptures.py",
            "--candidate", release / "fixed/images", "--reference", release / "fixed/reference",
            "--export-report", stage / "Games/LUO/Content/export-report.json",
            "--levels", stage / "Games/LUO/Levels", "--unity-root", args.unity_root.resolve(),
            "--out", unity_out, "--variant", "default"])
        if code:
            raise ValueError("Unity reference comparison failed")
        current = load(unity_out / "comparison.json")["results"]
        baseline = load(ROOT / r["unityComparison"])["results"]
        prior_run = load(ROOT / r["unityRun"])
        if not prior_run["success"] or len(current) != 6 or len(baseline) != 6:
            raise ValueError("Unity comparison coverage mismatch")
        by_view = {(v["scene"], v["view"]): v for v in baseline}
        for row in current:
            old = by_view[(row["scene"], row["view"])]
            for field in ("candidateSha256", "referenceSha256", "meanAbsSrgb", "rmseSrgb",
                          "meanAbsLinear", "rmseLinear", "maxChannelDifference",
                          "pixelsOverThreshold", "fractionOverThreshold"):
                if row[field] != old[field]:
                    raise ValueError("Unity comparison changed: " + row["scene"] + " " + row["view"] + " " + field)
        report["unityViews"] = current
        report["unityComparisonMatchesArchivedRun"] = True
        check()
        if sha(registration) != report["registrationSha256"] or sha(Path(__file__)) != report["toolSha256"]:
            raise ValueError("Audit inputs changed")
        report["passed"] = True
    except Exception as error:
        report["error"] = repr(error)
    (out / "run.json").write_text(json.dumps(report, indent=2) + chr(10), encoding="utf-8")
    print(json.dumps({k: report.get(k) for k in ("passed", "legacyDefaultComparisonPassed", "error")}))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())