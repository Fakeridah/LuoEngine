"""Verify the optional SDF text path against the archived regular TMP samples."""
import argparse
import hashlib
import json
from pathlib import Path
import statistics
import subprocess
import sys
import zipfile

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "Tests/Rendering/Capture"))
from CompareCaptures import read_rgb


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def metrics(reference, candidate):
    a = {i for i, v in enumerate(reference) if v >= 128}
    b = {i for i, v in enumerate(candidate) if v >= 128}
    return {"iou": len(a & b) / len(a | b) if a | b else 1,
            "mae": sum(abs(x-y) for x, y in zip(reference, candidate)) / len(reference)}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("app", "native", "shaders", "reference", "output"):
        parser.add_argument("--" + name, type=Path, required=True)
    parser.add_argument("--asset", type=Path, help="Also verify export from the original TMP asset.")
    parser.add_argument("--font", type=Path, default=ROOT / "Tests/Rendering/Fixtures/LuoApprovedSans.luofont")
    args = parser.parse_args()
    app, native, shaders, reference, output = (
        getattr(args, k).resolve() for k in ("app", "native", "shaders", "reference", "output"))
    fixture = args.font.resolve()
    asset = args.asset.resolve() if args.asset else None
    with zipfile.ZipFile(fixture) as archive:
        manifest = json.loads(archive.read("manifest.json"))
    records = [r for r in json.loads((reference / "Reference/reference.json").read_text(encoding="utf-8-sig"))["records"]
               if r["fontName"] == "LuoApprovedSans"]
    if len(records) != 18 or any(r["fontSha256"].upper() != manifest["sourceSha256"] for r in records):
        raise ValueError("Reference does not match the regular font asset.")
    if asset and sha(asset) != manifest["sourceSha256"]:
        raise ValueError("Original asset does not match the fixture.")
    output.mkdir(parents=True, exist_ok=False)
    font = output / "regular.luofont"
    font.write_bytes(fixture.read_bytes())
    if asset:
        exporter = Path(__file__).with_name("ExportTmpFont.py")
        for destination in (output / "export.luofont", output / "repeat.luofont"):
            subprocess.run([sys.executable, "-B", str(exporter), str(asset), str(destination)], check=True)
            if sha(font) != sha(destination):
                raise AssertionError("Font export differs from the fixture.")
    subset = output / "reference.json"
    subset.write_text(json.dumps({"records": records}, ensure_ascii=False, indent=2), encoding="utf-8")
    command = ["dotnet", str(app)]
    subprocess.run(command + ["--text-fixture", str(shaders), str(native), str(subset),
                              str(output / "gpu"), str(font), str(font), "0", "2"], check=True)
    rows = []
    for r in records:
        name, w, h = r["name"], r["width"], r["height"]
        ref = read_rgb(reference / "Reference" / (name + ".png"), w, h)[::3]
        candidate = read_rgb(output / "gpu" / (name + ".png"), w, h)[::3]
        old = read_rgb(reference / "Selected" / (name + ".png"), w, h)[::3]
        rows.append({"name": name, "sdf": metrics(ref, candidate), "gdi": metrics(ref, old)})
    if min(r["sdf"]["iou"] for r in rows) < .995 or max(r["sdf"]["mae"] for r in rows) > .1:
        raise AssertionError("SDF reference tolerance exceeded.")

    def capture(name, text, bold=False, font_path=font, check=True):
        path = output / (name + ".png")
        result = subprocess.run(command + ["--text", str(shaders), str(native), str(path),
            "320", "100", "30", text, str(font_path), str(bold).lower()], capture_output=True, text=True, encoding="utf-8", errors="replace")
        if check:
            result.check_returncode()
            return read_rgb(path, 320, 100)[::3]
        return result.returncode

    normal = capture("normal", "LUO 123")
    bold = capture("bold", "LUO 123", True)
    empty = capture("empty", "")
    fallback = capture("fallback", "A\U0010ffffB")
    question = capture("question", "A?B")
    multi = capture("multiline", "AAA\nBBB")
    wrapped = capture("wrapped", "LUO 123 LUO 123 LUO 123 LUO 123")
    def ink_height(image):
        rows = [y for y in range(100) if any(image[y*320:(y+1)*320])]
        return max(rows)-min(rows)+1 if rows else 0
    if ink_height(wrapped) <= 1.5*ink_height(normal):
        raise AssertionError("Long text did not wrap.")

    if not any(normal) or sum(bold) <= sum(normal) or any(empty) or fallback != question:
        raise AssertionError("SDF text smoke checks failed.")
    if not any(multi[:len(multi)//2]) or not any(multi[len(multi)//2:]):
        raise AssertionError("Multiline text did not occupy both halves.")
    bad = output / "invalid.luofont"
    bad.write_bytes(b"invalid archive")
    if capture("invalid", "A", font_path=bad, check=False) == 0:
        raise AssertionError("Invalid font was accepted.")

    result = subprocess.run(command + ["--measure-text", str(shaders), str(native), str(font)],
                            check=True, capture_output=True, text=True, encoding="utf-8", errors="replace")
    measurements = json.loads(result.stdout)
    with zipfile.ZipFile(font) as archive:
        m = json.loads(archive.read("manifest.json"))
    def width(text):
        ids = [m["characters"].get(str(ord(c)), m["characters"]["63"]) for c in text]
        advance = sum(m["glyphs"][str(g)][4] * m["glyphs"][str(g)][9] for g in ids)
        for a, b in zip(ids, ids[1:]):
            pair = m["pairs"].get(f"{a},{b}", [0]*6)
            advance += pair[2] + pair[5]
        return advance * 30 / m["pointSize"]
    for row in measurements:
        lines = row["text"].replace("\r\n", "\n").replace("\r", "\n").split("\n")
        expected = max(map(width, lines))
        height = len(lines) * m["lineHeight"] * 30 / m["pointSize"]
        if (abs(row["width"]-expected) > .01 or abs(row["doubleWidth"]-2*expected) > .02
                or abs(row["height"]-height) > .01):
            raise AssertionError("SDF measurement mismatch: " + repr(row))

    sources = ["Engine/Managed/Luo.Rendering/SdfFont.cs", "Engine/Managed/Luo.Rendering/TextRasterizer.cs",
               "Tests/Rendering/Capture/Program.cs", "Tests/Rendering/Tools/ExportTmpFont.py",
               "Tests/Rendering/Tools/VerifySdfFont.py"]
    report = {"passed": True, "assetSha256": manifest["sourceSha256"], "exportVerified": bool(asset), "fontSha256": sha(font),
              "nativeSha256": sha(native), "appSha256": sha(app),
              "renderingSha256": sha(app.with_name("Luo.Rendering.dll")),
              "sources": {p: sha(ROOT/p) for p in sources},
              "meanIou": statistics.mean(r["sdf"]["iou"] for r in rows),
              "meanMae": statistics.mean(r["sdf"]["mae"] for r in rows),
              "gdiMeanIou": statistics.mean(r["gdi"]["iou"] for r in rows),
              "records": rows, "measurements": measurements, "smokePassed": True}
    (output / "report.json").write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"18 samples passed. Mean IoU {report['meanIou']:.6f}, MAE {report['meanMae']:.6f}.")


if __name__ == "__main__":
    main()
