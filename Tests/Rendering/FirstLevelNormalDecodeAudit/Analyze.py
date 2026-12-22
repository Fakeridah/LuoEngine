"""Compare the released Windows image decoder with independent PNG decoding."""
import argparse
import hashlib
import json
from pathlib import Path
import struct
import subprocess
import sys
import zlib

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "Tests/Rendering/Capture"))
from CompareCaptures import read_rgb, paeth

STAGE = ROOT / "Out/PublishSource-70fdc91a9b874b2da71972aad9c71153-stage"
PACKAGE = ROOT / "Out/release/LuoEngine-preview-20261221-r33"
SOURCE_SHA = "4A0A0814BBC5BEC9C5B79E6FC3929089D6EF73D8F75FA92C378B3012F64E3F8F"
PACKAGE_SHA = "0BDDB26750CDC919B6F7988AFE32A282BCF5542ED0364A24A1BBC175D58925D5"


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def read_rgba(path):
    data = path.read_bytes()
    w, h, depth, color, _, _, _ = struct.unpack_from(">IIBBBBB", data, 16)
    if (depth, color) != (8, 6):
        raise ValueError("Expected an 8-bit RGBA PNG")
    rgb = read_rgb(path, w, h)  # Validates chunks, CRCs and RGB scanlines.
    pos, compressed = 8, bytearray()
    while pos < len(data):
        size = struct.unpack_from(">I", data, pos)[0]
        if data[pos+4:pos+8] == b"IDAT":
            compressed.extend(data[pos+8:pos+8+size])
        pos += size + 12
    raw = zlib.decompress(compressed)
    if len(raw) != (4*w+1)*h:
        raise ValueError("Invalid PNG scanlines")
    previous = bytearray(w)
    rgba = bytearray(w*h*4)
    for y in range(h):
        start = y*(4*w+1)
        mode = raw[start]
        row = bytearray(raw[start+4:start+4*w+1:4])
        for x in range(w):
            a, b, c = row[x-1] if x else 0, previous[x], previous[x-1] if x else 0
            prediction = (0, a, b, (a+b)//2, paeth(a,b,c))[mode]
            row[x] = (row[x]+prediction) & 255
        for x in range(w):
            i = y*w+x
            rgba[4*i:4*i+4] = rgb[3*i:3*i+3] + bytes((row[x],))
        previous = row
    return w, h, bytes(rgba)


def difference(actual, expected, w, h, reverse_rows=False):
    if len(actual) != len(expected) or len(actual) != w*h*4:
        raise ValueError("RGBA size mismatch")
    changed, maximum, total = 0, 0, 0
    for y in range(h):
        for x in range(w):
            i = 4*(y*w+x)
            j = 4*((h-1-y if reverse_rows else y)*w+x)
            d = [abs(actual[i+c]-expected[j+c]) for c in range(4)]
            changed += any(d)
            maximum = max(maximum, *d)
            total += sum(d)
    return {"differentPixels": changed, "maxChannelDifference": maximum, "totalAbsoluteDifference": total}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    output = args.output.resolve()
    output.relative_to(ROOT / "Out")
    source = Path(str(STAGE) + ".sources.json")
    if sha(source) != SOURCE_SHA or sha(PACKAGE / "package-manifest.json") != PACKAGE_SHA:
        raise ValueError("Release provenance changed")
    files = load(source)["files"]
    decoder = "Engine/Managed/Luo.Rendering/ImageDecoder.cs"
    if sha(STAGE / decoder).lower() != files[decoder].lower():
        raise ValueError("Frozen decoder changed")
    manifest = {f["path"].replace("\\", "/"): f["sha256"].upper()
                for f in load(PACKAGE / "package-manifest.json")["files"]}
    level_path = PACKAGE / "Games/LUO/Levels/FirstLevel.json"
    if sha(level_path) != manifest["Games/LUO/Levels/FirstLevel.json"]:
        raise ValueError("Published level changed")
    textures = sorted({o["material"]["normalTexture"] for o in load(level_path)["objects"]
                       if (o.get("material") or {}).get("normalTexture")})
    output.mkdir(parents=True, exist_ok=False)
    project = Path(__file__).with_name("NormalDecodeAudit.csproj")
    command = ["dotnet", "build", str(project), "-c", "Release", "-p:LuoFrozenRoot="+str(STAGE),
               "--artifacts-path", str(output/"obj"), "-o", str(output/"bin")]
    runs = []
    def run(command, log):
        result = subprocess.run(command, cwd=ROOT, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        (output/log).write_bytes(result.stdout)
        runs.append({"command": command, "exitCode": result.returncode})
        if result.returncode:
            raise RuntimeError("Command failed, see " + str(output/log))
        return result.stdout
    run(command, "build.log")
    results = []
    for i, name in enumerate(textures):
        path = PACKAGE / "Games/LUO" / name
        key = "Games/LUO/" + name
        if sha(path) != manifest[key]:
            raise ValueError("Published texture changed: " + name)
        raw = output / ("texture-%d.rgba" % i)
        run(["dotnet", str(output/"bin/NormalDecodeAudit.dll"), str(path), str(raw)], "decode-%d.log" % i)
        w, h, expected = read_rgba(path)
        actual = raw.read_bytes()
        results.append({"texture": name, "sha256": sha(path), "width": w, "height": h,
                        "decodedSha256": sha(raw), "direct": difference(actual, expected, w, h),
                        "verticallyReversed": difference(actual, expected, w, h, True)})
    report = {"sourceManifestSha256": SOURCE_SHA, "packageManifestSha256": PACKAGE_SHA,
              "decoderSha256": sha(STAGE/decoder), "textures": results,
              "limitations": ["CPU image decoding only. GPU sampling, mip generation and Unity import are untested."]}
    (output/"results.json").write_text(json.dumps(report, indent=2)+"\n", encoding="utf-8")
    (output/"run.json").write_text(json.dumps(runs, indent=2)+"\n", encoding="utf-8")
    artifacts = [p for p in output.iterdir() if p.is_file()]
    artifacts += [Path(__file__), project, project.with_name("Program.cs")]
    (output/"manifest.json").write_text(json.dumps({"files": {p.relative_to(ROOT).as_posix(): sha(p)
        for p in artifacts}}, indent=2)+"\n", encoding="utf-8")
    print(json.dumps(results, indent=2))


if __name__ == "__main__":
    main()
