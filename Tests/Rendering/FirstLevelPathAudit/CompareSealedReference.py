"""Compare the r64 first-level frame to the sealed r55 Unity reference."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()

def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))

def require(condition, message):
    if not condition:
        raise ValueError(message)

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    root = args.root.resolve()
    capture_tools = root / "Tests/Rendering/Capture"
    sys.path.insert(0, str(capture_tools))
    from CompareCaptures import read_rgb

    r55 = root / "Out/ReleaseR55Rendering-20261221-01"
    r64 = root / "Out/FirstLevelRenderR64-20261221-01"
    unity = root / "Out/FirstLevelReference-20261220-r05"
    seal = r55 / "manifest.json"
    require(sha(seal) == "9A3D186225CBC71BBD25226119C31562D9D5F13A57742919DB3BE25B4069C697",
            "r55 seal mismatch")
    sealed = load(seal)["files"]
    old_run = r55 / "first-level/run.json"
    old_png = r55 / "first-level/capture/first-level.png"
    old_rgba = r55 / "first-level/capture/first-level.rgba"
    for path in (old_run, old_png, old_rgba):
        require(sealed.get(path.relative_to(root).as_posix()) == sha(path), "Unsealed input: " + str(path))
    old = load(old_run)
    require(old["success"], "r55 capture did not pass")
    new_result = r64 / "result.json"
    require(sha(new_result) == "1381844AAFBBB95A923AB7DD80831818B68ECDFB4039130CB1A88A06CBB7D67A",
            "r64 result mismatch")
    new = load(new_result)
    require(new["status"] == "passed", "r64 capture did not pass")
    new_png, new_rgba = r64 / "capture/first-level.png", r64 / "capture/first-level.rgba"
    for path, old_path in ((new_png, old_png), (new_rgba, old_rgba)):
        require(new["comparisonToR63"][path.name]["current"] == sha(path), "r64 capture hash mismatch")
        require(path.read_bytes() == old_path.read_bytes(), "r55 and r64 captures differ")
    batch = unity / "batch.json"
    require(sha(batch) == "CEB3F32BB50173243CEAA8EF670B6471D24435BFC0F9CB85A5FCAE4D1B2ABA5D",
            "Unity reference batch changed")
    reference = unity / "unity.png"
    require(load(batch)["result"] == "passed" and
            load(batch)["artifacts"]["unity.png"].upper() == sha(reference) ==
            old["comparison"]["unityReferenceSha256"].upper(), "Unity reference mismatch")
    a, b = read_rgb(new_png, 640, 360), read_rgb(reference, 640, 360)
    diff = [abs(x-y) for x,y in zip(a,b)]
    per_channel = [sum(diff[c::3]) / (640*360) for c in range(3)]
    mae = sum(diff) / len(diff) / 255
    over8 = sum(max(diff[i:i+3]) > 8 for i in range(0, len(diff), 3))
    maximum = max(diff)
    previous = old["comparison"]
    require(abs(mae-previous["unityMeanAbsSrgb"]) < 1e-12 and
            over8 == previous["unityPixelsOver8"] and maximum == previous["unityMaxChannelDifference"],
            "Recomputed metrics differ from the sealed r55 report")
    paths = (seal, old_run, old_png, old_rgba, new_result, new_png, new_rgba, batch, reference,
             capture_tools / "CompareCaptures.py")
    report = {
        "status": "passed",
        "scope": "Offline static first-level RGB comparison, 640x360, hidden-window r64 capture.",
        "scriptSha256": sha(Path(__file__).resolve()),
        "inputs": {p.relative_to(root).as_posix(): sha(p) for p in paths},
        "r55AndR64PngAndRgbaIdentical": True,
        "meanAbsoluteRgb": per_channel,
        "meanAbsoluteSrgb": mae,
        "pixelsWithMaxChannelDifferenceOver8": over8,
        "maxChannelDifference": maximum,
        "limits": ["Unity reference is an editor-mode URP camera request.",
                   "No dynamic Unity comparison or fixed-camera r64 GPU regression was run."],
    }
    with args.output.open("x", encoding="utf-8", newline="\n") as f:
        json.dump(report, f, indent=2)
        f.write("\n")
    print("Static comparison passed:", mae, over8, maximum)

if __name__ == "__main__":
    main()