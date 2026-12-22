"""Tests for the generated periodic rank tile and its spectrum."""
import importlib.util
import math
from pathlib import Path
import re
import unittest

ROOT=Path(__file__).resolve().parents[3]
HEADER=ROOT/"Engine/Native/src/renderer_blue_noise.h"
spec=importlib.util.spec_from_file_location("noise",Path(__file__).with_name("GenerateBlueNoise.py"))
noise=importlib.util.module_from_spec(spec)
spec.loader.exec_module(noise)

def low_energy(values):
    n=64
    result=0.0
    for ky in range(-3,4):
        for kx in range(-3,4):
            if kx==0 and ky==0:
                continue
            real=imag=0.0
            for y in range(n):
                for x in range(n):
                    v=values[y*n+x]-.5
                    a=2*math.pi*(kx*x+ky*y)/n
                    real+=v*math.cos(a)
                    imag+=v*math.sin(a)
            result+=real*real+imag*imag
    return result

class BlueNoiseTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        text=HEADER.read_text(encoding="ascii").split("{",1)[1].split("}",1)[0]
        cls.values=[int(x) for x in re.findall(r"\d+",text)]
    def test_uniform_histogram(self):
        self.assertEqual(len(self.values),4096)
        self.assertTrue(all(self.values.count(i)==16 for i in range(256)))
    def test_low_frequencies_suppressed(self):
        blue=[int(x<128) for x in self.values]
        white=[int(x<2048) for x in noise.permutation()]
        self.assertLess(low_energy(blue),low_energy(white)*.2)
    def test_generated_tile(self):
        self.assertEqual(noise.render_header(noise.generate()).encode("ascii"),HEADER.read_bytes())

if __name__=="__main__":
    unittest.main()
