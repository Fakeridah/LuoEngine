"""Checks generated sky geometry and the actual RGBE resource."""
import math
from pathlib import Path
import sys
import unittest

sys.path.insert(0, str(Path(__file__).parent / "Tools"))
import GenerateProceduralSky as sky

RESOURCE = Path(__file__).resolve().parents[2] / "Engine/Assets/Skies/DefaultProcedural.hdr"


def read_rgbe(path):
    with path.open("rb") as stream:
        if stream.readline().strip() != b"#?RADIANCE":
            raise ValueError("invalid RGBE signature")
        if stream.readline().strip() != b"FORMAT=32-bit_rle_rgbe" or stream.readline().strip():
            raise ValueError("invalid RGBE format")
        sy, h, sx, w = stream.readline().split()
        if (sy, sx) != (b"-Y", b"+X"):
            raise ValueError("unsupported orientation")
        w, h = int(w), int(h)
        pixels = []
        for _ in range(h):
            if stream.read(4) != bytes((2, 2, w >> 8, w & 255)):
                raise ValueError("invalid scanline")
            channels = []
            for _ in range(4):
                channel = bytearray()
                while len(channel) < w:
                    code = stream.read(1)
                    if not code or code[0] == 0:
                        raise ValueError("invalid RLE")
                    n = code[0]
                    if n > 128:
                        value = stream.read(1)
                        if not value:
                            raise ValueError("truncated RLE")
                        channel.extend(value * (n-128))
                    else:
                        channel.extend(stream.read(n))
                    if len(channel) > w:
                        raise ValueError("invalid RLE length")
                channels.append(channel)
            for r, g, b, e in zip(*channels):
                scale = 0 if e == 0 else math.ldexp(1.0, e-136)
                pixels.append((r*scale, g*scale, b*scale))
        if stream.read(1):
            raise ValueError("trailing data")
    return w, h, pixels


class ProceduralSkyTests(unittest.TestCase):
    def test_geometry_and_scattering(self):
        sun = sky.normalized(sky.SUN)
        bright = sky.radiance(sun[1], 1, sun[1], sky.SUN_COLOR)
        away = sky.radiance(sun[1], 2*sun[1]**2-1, sun[1], sky.SUN_COLOR)
        zenith = sky.radiance(1, sun[1], sun[1], sky.SUN_COLOR)
        ground = sky.radiance(-1, -sun[1], sun[1], sky.SUN_COLOR)
        self.assertGreater(sum(bright), 10*sum(away))
        self.assertGreater(zenith[2], zenith[0])
        self.assertGreater(ground[0], ground[2])
        self.assertIsNone(sky.sun_depth(sky.EARTH+0.001, -sky.EARTH))
        with self.assertRaises(ValueError):
            sky.normalized((0, 0, 0))
        with self.assertRaises(ValueError):
            sky.normalized((float("nan"), 0, 0))

    def test_resource(self):
        w, h, pixels = read_rgbe(RESOURCE)
        self.assertEqual((w, h), (1024, 512))
        self.assertEqual(len(pixels), w*h)
        sun = sky.normalized(sky.SUN)
        samples = [(0, 0), (w//2, h//2), (w//4, h//4), (w-1, h-1)]
        for x, y in samples:
            theta, phi = (y+.5)*math.pi/h, ((x+.5)/w-.5)*2*math.pi
            mu = math.cos(theta)
            cos_sun = math.sin(theta)*(math.sin(phi)*sun[0]+math.cos(phi)*sun[2])+mu*sun[1]
            reference = sky.radiance(mu, cos_sun, sun[1], sky.SUN_COLOR)
            for actual, expected in zip(pixels[y*w+x], reference):
                self.assertLessEqual(abs(actual-expected), max(reference)/128)
        x = int((math.atan2(sun[0], sun[2])/(2*math.pi)+.5)*w) % w
        y = int(math.acos(sun[1])*h/math.pi)
        self.assertGreater(max(pixels[y*w+x]), 5)


if __name__ == "__main__":
    unittest.main()
