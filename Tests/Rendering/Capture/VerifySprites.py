"""Verify fitted and fading screen sprites through the managed GPU capture tool."""
import argparse
import math
from pathlib import Path
import struct
import subprocess
import tempfile
import zlib

from VerifyCaptures import read_png


def white_png(path):
    def chunk(tag, data):
        return (struct.pack(">I", len(data)) + tag + data +
                struct.pack(">I", zlib.crc32(tag + data) & 0xffffffff))
    path.write_bytes(
        b"\x89PNG\r\n\x1a\n" +
        chunk(b"IHDR", struct.pack(">IIBBBBB", 8, 8, 8, 6, 0, 0, 0)) +
        chunk(b"IDAT", zlib.compress((b"\0" + b"\xff" * 32) * 8)) +
        chunk(b"IEND", b""))


def srgb_byte(linear):
    value = 12.92 * linear if linear <= .0031308 else 1.055 * math.pow(linear, 1 / 2.4) - .055
    return round(255 * value)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--app", type=Path, required=True, help="Luo.Rendering.Capture.dll")
    parser.add_argument("--native", type=Path, required=True, help="LuoCaptureNative.dll")
    parser.add_argument("--shaders", type=Path, required=True)
    args = parser.parse_args()
    with tempfile.TemporaryDirectory(prefix="LuoSpriteTest-") as directory:
        root = Path(directory)
        image = root / "white.png"
        white_png(image)
        for width, height in ((160, 120), (240, 100)):
            images = []
            for mode in ("--sprite", "--sprite-bleed"):
                output = root / (mode[2:] + ".png")
                subprocess.run(["dotnet", str(args.app.resolve()), mode, str(args.shaders.resolve()),
                                str(args.native.resolve()), str(image), str(output),
                                "1600", "900", str(width), str(height)], check=True)
                images.append(read_png(output, width, height))
            def red(pixels, x, y):
                return pixels[(y * width + x) * 4]
            margin_x = (width - min(width, height * 16 / 9)) / 2
            margin_y = (height - min(height, width * 9 / 16)) / 2
            if margin_y > 1:
                points = [(width // 2, y, (y + .5) / margin_y) for y in (0, 7, 14)]
            else:
                points = [(x, height // 2, (x + .5) / margin_x) for x in (0, 15, 30)]
            for x, y, alpha in points:
                if red(images[0], x, y) != 0 or abs(red(images[1], x, y) - srgb_byte(alpha)) > 3:
                    raise AssertionError(f"{width}x{height}: unexpected fade at {x},{y}")
            if red(images[1], width // 2, height // 2) != 255:
                raise AssertionError("Canvas center is not opaque")
            print(f"{width}x{height} fitted canvas and edge fade verified")


if __name__ == "__main__":
    main()
