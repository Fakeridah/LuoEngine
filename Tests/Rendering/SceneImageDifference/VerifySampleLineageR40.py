"""Verify the archived r40 fixed images against the controlled r18 sample experiment."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "Tests/Rendering/Capture"))
from CompareCaptures import read_rgb

R40 = ROOT / "Out/RenderingReleaseR40-20261221-r01/fixed/images"
R24 = ROOT / "Out/RenderingReleaseR24-20261221-r01"
DEFAULT = ROOT / "Out/DeferredR18Scene-20261221-r01/images"
CONTROL = ROOT / "Out/DeferredR18ControlledSamples-20261221-r01"
LEGACY = ROOT / "Tests/Rendering/DeferredSceneHost/Evidence-2026-12-20-r01"
SEAL = ROOT / "Out/ReleaseR40FixedRegistration-20261221-01/seal.json"
LOG = ROOT / "Out/DeferredHostR40-20261221-01/scene-parity.log"
REFERENCE = ROOT / "Tests/Rendering/Captures/RenderHostProposed-2026-12-20-r01/host"
PINS = {
    SEAL: "1922364CEA46AD83DE4D8DAD217B5F89D5A9A0D3B5A82001CA8B55254E091CC3",
    R24 / "manifest.json": "0CF88D589BD105315E01CD7240FB023ABD3DAA677CE9E7F937629AB2116F87CF",
    CONTROL / "manifest.json": "81D63D165931201DDEFAAE813A64C10F565543F8F1B771FCCF22136D46CF126E",
    LEGACY / "manifest.json": "10DFA22873DAB76A054FB9733ED2C1E3FFB35B3B968F52BF138679258C9D3061",
    R40 / "capture.json": "21A2B50F88DD4220E60191386635F44DBE36F5AA927A37B6C595FB2141D35FCD",
    R40 / "host-diagnostics.json": "E6CBA8E4ABA6A0F11ED592AC67BBA03B1C9ED3D5C12E21FC336223B556B904AF",
    DEFAULT / "capture.json": "2D652357FCA4D3CA8DBD929D37B4C7A143CA98C895809166953CDA82987EB3FC",
    DEFAULT / "host-diagnostics.json": "EED11AF3CBFCA6BC4CBDA83F2388BFC38D0DCF4A7675F637126E430DECC7C714",
    LOG: "B8E7341DB8EEBA9AC3AE4165091E93DCACC2A75AB59589D054EBE76C6C16D9D0",
}


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def require(value, message):
    if not value:
        raise ValueError(message)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    for path, digest in PINS.items():
        require(sha(path) == digest, "Changed evidence: " + str(path))
    seal = load(SEAL)["captures"]["fixed"]
    manifests = {p: load(p / "manifest.json")["files"] for p in (R24, CONTROL, LEGACY)}

    def checked(path, directory, key):
        require(sha(path) == manifests[directory][key].upper(), "Changed artifact: " + str(path))
        return path

    def archived(path, directory):
        return checked(path, directory, path.relative_to(ROOT).as_posix())

    def legacy(path):
        return checked(path, LEGACY, path.relative_to(LEGACY).as_posix())

    diag40 = load(R40 / "host-diagnostics.json")
    diag24 = load(archived(R24 / "fixed/images/host-diagnostics.json", R24))
    diag18 = load(DEFAULT / "host-diagnostics.json")
    controlled = load(archived(CONTROL / "images/host-diagnostics.json", CONTROL))
    legacy_diag = load(legacy(LEGACY / "host-diagnostics.json"))
    for key in ("referenceSha256", "bridgeSourceSha256", "contractSourceSha256",
                "gameAssemblySha256", "gameSourceTreeSha256", "physicsNativeSha256",
                "captureNativeSha256", "rendererSourceSha256", "shaders"):
        require(diag18[key] == controlled[key], "Controlled experiment changed " + key)
    require(diag40["referenceSha256"] == diag24["referenceSha256"] == diag18["referenceSha256"],
            "Reference changed")
    names = ["Test_" + s for s in "ABC"]
    for d in (diag40, diag24, diag18, controlled, legacy_diag):
        require([s["scene"] for s in d["scenes"]] == names, "Scene order changed")
    require([s["samples"] for s in diag40["scenes"]] == [2, 1, 1], "r40 samples changed")
    require([s["samples"] for s in controlled["scenes"]] == [2, 2, 2], "Control samples changed")
    require([s["originalSamples"] for s in controlled["scenes"]] == [2, 1, 1], "Control defaults changed")
    capture40 = load(R40 / "capture.json")
    capture24 = load(archived(R24 / "fixed/images/capture.json", R24))
    capture18 = load(DEFAULT / "capture.json")
    capture_control = load(archived(CONTROL / "images/capture.json", CONTROL))
    require(capture40["scenes"] == capture24["scenes"], "r40 and r24 camera records differ")
    require(capture18["scenes"] == capture_control["scenes"], "r18 cameras changed")
    for new, old in zip(capture40["scenes"], capture18["scenes"]):
        new = json.loads(json.dumps(new))
        for field in ("camera", "detailCamera"):
            require(new[field].pop("temporalHistoryRevision", 0) == 0, "Unexpected camera history")
        require(new == old, "Camera or level differs across releases")
    previous_log = {r["name"]: r for r in load(LOG)}
    rows = []
    for scene in names:
        for view in ("spawn", "detail"):
            name = f"{scene}-{view}.png"
            current = R40 / name
            require(sha(current) == seal["fixed/images/" + name]["sha256"], "r40 seal mismatch")
            release24 = archived(R24 / "fixed/images" / name, R24)
            old_default = DEFAULT / name
            control = archived(CONTROL / "images" / name, CONTROL)
            baseline = legacy(LEGACY / "images" / name)
            require(sha(current) == sha(release24) == sha(old_default), "Default lineage mismatch")
            require(sha(control) == sha(baseline), "Controlled image differs from legacy")
            reference = REFERENCE / name
            logged = previous_log[name]
            require(sha(reference) == logged["referenceSha256"].upper(), "Reference changed")
            a, b = read_rgb(current, 960, 540), read_rgb(reference, 960, 540)
            errors = [max(abs(a[i+j]-b[i+j]) for j in range(3)) for i in range(0, len(a), 3)]
            maximum, over1 = max(errors), sum(e > 1 for e in errors)
            legacy_rgb = read_rgb(baseline, 960, 540)
            legacy_errors = [max(abs(legacy_rgb[i+j]-b[i+j]) for j in range(3))
                             for i in range(0, len(b), 3)]
            legacy_max, legacy_over1 = max(legacy_errors), sum(e > 1 for e in legacy_errors)
            require(legacy_max <= 1, "Controlled baseline differs from comparison reference")
            require(sha(current) == logged["candidateSha256"].upper() and
                    maximum == logged["maxChannelError"] and over1 == logged["pixelsOver1"],
                    "r40 comparison log mismatch")
            rows.append({"name": name, "r40Samples": diag40["scenes"][names.index(scene)]["samples"],
                         "r18ControlledSamples": 2, "r40EqualsR24AndR18Default": True,
                         "r18ControlledEqualsLegacy": True, "maxChannelError": maximum,
                         "pixelsOver1": over1, "legacyVsReferenceMax": legacy_max,
                         "legacyVsReferencePixelsOver1": legacy_over1})
    report = {"scope": "Archived static images and sample metadata; r40 forced 2x was not run.",
              "scriptSha256": sha(Path(__file__)),
              "pins": {str(p.relative_to(ROOT)): h for p, h in PINS.items()}, "images": rows}
    with args.output.open("x", encoding="utf-8") as output:
        json.dump(report, output, indent=2)
        output.write("\n")
    print("Verified six archived image lineages and r40 pixel differences.")


if __name__ == "__main__":
    main()
