"""Generate the approved menu's arrow marks from LuoMenuMark's line geometry."""
import argparse
from pathlib import Path
import struct
import zlib

ROOT = Path(__file__).resolve().parents[3]
OUTPUT = ROOT / "Games/LUO/Content/UI"
WIDTH, HEIGHT = 160, 128
LINES = {
    "Left": ((25, 29, 12, 16), (12, 16, 25, 3)),
    "Right": ((15, 29, 28, 16), (28, 16, 15, 3)),
}

def inside(x, y, line):
    ax, ay, bx, by = line
    dx, dy = bx-ax, by-ay
    t = ((x-ax)*dx + (y-ay)*dy)/(dx*dx + dy*dy)
    if not 0 <= t <= 1:
        return False
    return (x-ax-t*dx)**2 + (y-ay-t*dy)**2 <= (2.7/2)**2

def png(lines):
    raw = bytearray()
    for py in range(HEIGHT):
        raw.append(0)
        for px in range(WIDTH):
            coverage = sum(any(inside((px+(sx+.5)/4)/4, 32-(py+(sy+.5)/4)/4, line)
                               for line in lines)
                           for sy in range(4) for sx in range(4))
            raw.extend((255, 255, 255, round(255*coverage/16)))
    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag+data)&0xffffffff)
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", WIDTH, HEIGHT, 8, 6, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--write", action="store_true")
    args = parser.parse_args()
    for name, lines in LINES.items():
        path = OUTPUT / ("MenuArrow"+name+".png")
        data = png(lines)
        if args.write:
            path.write_bytes(data)
        elif not path.is_file() or path.read_bytes() != data:
            raise SystemExit("Generated mark differs: " + str(path))
        print(name, "written" if args.write else "verified")

if __name__ == "__main__":
    main()
