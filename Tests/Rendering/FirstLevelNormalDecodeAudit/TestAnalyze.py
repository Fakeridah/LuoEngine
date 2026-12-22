import struct
import tempfile
import unittest
from pathlib import Path
import zlib
import Analyze


def chunk(tag, data):
    return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag+data) & 0xffffffff)


def predictor(mode, a, b, c):
    if mode == 0: return 0
    if mode == 1: return a
    if mode == 2: return b
    if mode == 3: return (a+b)//2
    p = a+b-c
    distances = (abs(p-a), abs(p-b), abs(p-c))
    return (a, b, c)[distances.index(min(distances))]


class DecodeTests(unittest.TestCase):
    def test_all_png_filters_and_alpha(self):
        w, h = 4, 5
        pixels = bytes((i*73+19) % 256 for i in range(w*h*4))
        stride = w*4
        raw = bytearray()
        for y in range(h):
            raw.append(y)
            row = pixels[y*stride:(y+1)*stride]
            prev = pixels[(y-1)*stride:y*stride] if y else bytes(stride)
            for x, value in enumerate(row):
                a = row[x-4] if x >= 4 else 0
                b = prev[x]
                c = prev[x-4] if x >= 4 else 0
                raw.append((value-predictor(y,a,b,c)) & 255)
        png = (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w,h,8,6,0,0,0))
               + chunk(b"IDAT", zlib.compress(raw)) + chunk(b"IEND", b""))
        with tempfile.TemporaryDirectory() as d:
            path = Path(d)/"test.png"
            path.write_bytes(png)
            self.assertEqual(Analyze.read_rgba(path), (w,h,pixels))

    def test_row_orientation_and_alpha_difference(self):
        image = bytes((1,2,3,4, 5,6,7,8))
        flipped = image[4:] + image[:4]
        self.assertEqual(Analyze.difference(image, flipped, 1, 2, True)["differentPixels"], 0)
        self.assertEqual(Analyze.difference(image, flipped, 1, 2)["differentPixels"], 2)
        self.assertEqual(Analyze.difference(bytes((1,2,3,5)), image[:4], 1, 1)["maxChannelDifference"], 1)

    def test_invalid_size(self):
        with self.assertRaises(ValueError):
            Analyze.difference(b"", b"", 1, 1)


if __name__ == "__main__":
    unittest.main()
