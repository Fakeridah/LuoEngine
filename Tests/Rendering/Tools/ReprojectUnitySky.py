"""Reproject linear float Unity sky faces to a Radiance RGBE panorama."""
import argparse
from array import array
import hashlib
import json
import math
from pathlib import Path
import sys

from GenerateProceduralSky import encode_channel, rgbe

NAMES = ("posX", "negX", "posY", "negY", "posZ", "negZ")


def sha(data):
    return hashlib.sha256(data).hexdigest()


def dot(a, b):
    return sum(x * y for x, y in zip(a, b))


def vector(value):
    result = tuple(float(value[c]) for c in "xyz")
    if not all(math.isfinite(v) for v in result) or abs(dot(result, result) - 1) > 0.0001:
        raise ValueError("Invalid face basis vector")
    return result


def load_faces(directory, metadata):
    size = metadata["faceSize"]
    if metadata["formatVersion"] != 1 or not 1 <= size <= 2048:
        raise ValueError("Unsupported face format or size")
    entries = metadata["faces"]
    if len(entries) != 6 or {f["name"] for f in entries} != set(NAMES):
        raise ValueError("Six named faces are required")
    faces = []
    for face in entries:
        forward, right, up = (vector(face[k]) for k in ("forward", "right", "up"))
        if max(abs(dot(a, b)) for a, b in ((forward, right), (forward, up), (right, up))) > 0.0001:
            raise ValueError("Face basis is not orthogonal")
        data = (directory / (face["name"] + ".f32")).read_bytes()
        if len(data) != size * size * 12 or sha(data) != face["sha256"]:
            raise ValueError("Face size or hash mismatch: " + face["name"])
        values = array("f")
        values.frombytes(data)
        if sys.byteorder != "little":
            values.byteswap()
        if not all(math.isfinite(v) for v in values):
            raise ValueError("Non-finite face data")
        faces.append((forward, right, up, values))
    return size, faces


def sample(direction, faces, size):
    forward, right, up, data = max(faces, key=lambda f: dot(direction, f[0]))
    depth = dot(direction, forward)
    if depth <= 0:
        raise ValueError("Direction is outside the cubemap")
    x = max(0.0, min(size - 1.0, (dot(direction, right) / depth + 1) * size / 2 - .5))
    y = max(0.0, min(size - 1.0, (dot(direction, up) / depth + 1) * size / 2 - .5))
    x0, y0 = int(x), int(y)
    x1, y1 = min(x0 + 1, size - 1), min(y0 + 1, size - 1)
    fx, fy = x - x0, y - y0
    a, b = (y0 * size + x0) * 3, (y0 * size + x1) * 3
    c, d = (y1 * size + x0) * 3, (y1 * size + x1) * 3
    return tuple(max(0.0, ((data[a+k] * (1-fx) + data[b+k] * fx) * (1-fy) +
                           (data[c+k] * (1-fx) + data[d+k] * fx) * fy)) for k in range(3))


def project(size, faces, width, height, stream):
    stream.write(f"#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y {height} +X {width}\n".encode("ascii"))
    longitude = [((x + .5) / width - .5) * 2 * math.pi for x in range(width)]
    xs, zs = [math.sin(v) for v in longitude], [math.cos(v) for v in longitude]
    for y in range(height):
        theta = (y + .5) * math.pi / height
        h, v = math.sin(theta), math.cos(theta)
        row = [rgbe(sample((xs[x] * h, v, zs[x] * h), faces, size)) for x in range(width)]
        stream.write(bytes((2, 2, width >> 8, width & 255)))
        for channel in range(4):
            stream.write(encode_channel([p[channel] for p in row]))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path, help="Unity environment output directory")
    parser.add_argument("output", type=Path, help="New HDR file")
    parser.add_argument("--report", type=Path, required=True, help="New provenance JSON file")
    parser.add_argument("--width", type=int, default=1024)
    parser.add_argument("--height", type=int, default=512)
    args = parser.parse_args()
    if not (8 <= args.width <= 32767 and 1 <= args.height <= 16384):
        parser.error("Invalid Radiance dimensions")
    if args.output.exists() or args.report.exists() or args.output.resolve() == args.report.resolve():
        parser.error("Output files must be new and distinct")
    metadata = json.loads((args.source / "environment.json").read_text(encoding="utf-8-sig"))
    size, faces = load_faces(args.source, metadata)
    with args.output.open("xb") as stream:
        project(size, faces, args.width, args.height, stream)
    report = {
        "formatVersion": 1, "projection": "equirectangular, +Z forward, +Y up",
        "width": args.width, "height": args.height, "outputSha256": sha(args.output.read_bytes()),
        "unityCapture": metadata,
    }
    with args.report.open("x", encoding="utf-8", newline="\n") as stream:
        json.dump(report, stream, indent=2, ensure_ascii=False, allow_nan=False)
        stream.write("\n")


if __name__ == "__main__":
    main()