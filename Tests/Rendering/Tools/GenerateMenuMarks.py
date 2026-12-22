"""Generate transparent screen sprites from the original LUO menu mark geometry."""
import argparse
import hashlib
import json
import math
from pathlib import Path
import struct
import zlib

SOURCE = "Assets/Ridah/GameFramework/UI/Menu/Scripts/LuoMenuMark.cs"
SOURCE_SHA = "02b06c13177c13aab1826ab760bad138c3e4397466aff1540aa3aed46f2a99b5"
SCALE = 2
SAMPLES = 8
MARKS = ("Brand", "Left", "Right", "Return", "KeyFrame", "Dot", "Check")


def geometry(mark):
    width, height = (160, 54) if mark == "Brand" else (40, 32)
    polygons = []

    def box(x, y, xx, yy):
        polygons.append([(x, y), (xx, y), (xx, yy), (x, yy)])

    def line(x, y, xx, yy, thickness):
        dx, dy = xx - x, yy - y
        length = math.hypot(dx, dy)
        if length == 0:
            return
        nx, ny = -dy / length * thickness / 2, dx / length * thickness / 2
        polygons.append([(x-nx, y-ny), (xx-nx, yy-ny), (xx+nx, yy+ny), (x+nx, y+ny)])

    def arc(x, y, outer, inner, start, end, steps):
        def point(radius, angle):
            a = math.radians(angle)
            return (x + radius * math.cos(a), y + radius * math.sin(a))
        for i in range(steps):
            a, b = start + (end-start)*i/steps, start + (end-start)*(i+1)/steps
            polygons.append([point(outer, a), point(outer, b), point(inner, b), point(inner, a)])

    if mark == "Brand":
        box(2, 0, 13, 54)
        box(2, 0, 43, 11)
        box(48, 25, 59, 54)
        box(88, 25, 99, 54)
        arc(73.5, 25, 25.5, 14.5, 180, 360, 32)
        arc(132, 27, 28, 17, 0, 360, 64)
    elif mark == "Dot":
        polygons.append([(20 + 20*math.cos(2*math.pi*i/48), 16 + 16*math.sin(2*math.pi*i/48))
                         for i in range(48)])
    else:
        lines = {
            "Left": [(25,29,12,16,2.7), (12,16,25,3,2.7)],
            "Right": [(15,29,28,16,2.7), (28,16,15,3,2.7)],
            "Check": [(7,16,16,7,3.5), (16,7,34,26,3.5)],
            "Return": [(32,27,32,13,2.4), (32,13,7,13,2.4), (7,13,14,20,2.4), (7,13,14,6,2.4)],
            "KeyFrame": [(4,1,36,1,1.6), (4,31,36,31,1.6), (1,4,1,28,1.6),
                         (39,4,39,28,1.6), (1,4,4,1,1.6), (36,1,39,4,1.6),
                         (1,28,4,31,1.6), (36,31,39,28,1.6)]}
        for segment in lines[mark]:
            line(*segment)
    return width, height, polygons


def raster(mark):
    width, height, polygons = geometry(mark)
    factor = SCALE * SAMPLES
    sw, sh = width * factor, height * factor
    coverage = bytearray(sw * sh)
    for polygon in polygons:
        low = max(0, math.ceil((height - max(y for _, y in polygon)) * factor - .5))
        high = min(sh, math.floor((height - min(y for _, y in polygon)) * factor - .5) + 1)
        for row in range(low, high):
            y = height - (row + .5) / factor
            xs = []
            for i, (x1, y1) in enumerate(polygon):
                x2, y2 = polygon[(i + 1) % len(polygon)]
                if (y1 <= y < y2) or (y2 <= y < y1):
                    xs.append(x1 + (y-y1) * (x2-x1) / (y2-y1))
            xs.sort()
            for i in range(0, len(xs) - 1, 2):
                start = max(0, math.ceil(xs[i] * factor - .5))
                end = min(sw, math.ceil(xs[i+1] * factor - .5))
                if end > start:
                    offset = row * sw
                    coverage[offset+start:offset+end] = b"\1" * (end-start)
    w, h = width * SCALE, height * SCALE
    rgba = bytearray()
    for y in range(h):
        rgba.append(0)
        for x in range(w):
            count = sum(sum(coverage[(y*SAMPLES+dy)*sw+x*SAMPLES:(y*SAMPLES+dy)*sw+(x+1)*SAMPLES])
                        for dy in range(SAMPLES))
            alpha = round(255 * count / (SAMPLES * SAMPLES))
            rgba.extend((255, 255, 255, alpha))

    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xffffffff)
    png = (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0))
           + chunk(b"sRGB", b"\0") + chunk(b"IDAT", zlib.compress(rgba, 9)) + chunk(b"IEND", b""))
    return w, h, png


def build():
    files, entries = {}, []
    for mark in MARKS:
        w, h, png = raster(mark)
        name = mark + ".png"
        files[name] = png
        entries.append({"name": name, "width": w, "height": h, "sha256": hashlib.sha256(png).hexdigest()})
    manifest = {"source": SOURCE, "sourceSha256": SOURCE_SHA, "scale": SCALE, "samplesPerAxis": SAMPLES,
                "method": "Original menu mark geometry, supersampled into straight-alpha white PNGs.",
                "marks": entries}
    files["manifest.json"] = (json.dumps(manifest, indent=2) + "\n").encode("utf-8")
    return files


def main():
    parser = argparse.ArgumentParser()
    group = parser.add_mutually_exclusive_group(required=True)
    group.add_argument("--output", type=Path)
    group.add_argument("--verify", type=Path)
    parser.add_argument("--unity-source", type=Path)
    args = parser.parse_args()
    if args.unity_source and hashlib.sha256((args.unity_source / SOURCE).read_bytes()).hexdigest() != SOURCE_SHA:
        raise ValueError("Original mark source differs")
    files = build()
    if args.verify:
        for name, data in files.items():
            if (args.verify / name).read_bytes() != data:
                raise ValueError(f"Generated mark differs: {name}")
        print("Menu mark images and manifest verified.")
    else:
        args.output.mkdir(parents=True, exist_ok=True)
        if any(args.output.iterdir()):
            raise ValueError("Output must be empty or nonexistent")
        for name, data in files.items():
            (args.output / name).write_bytes(data)
        print("Menu mark images written.")


if __name__ == "__main__":
    main()
