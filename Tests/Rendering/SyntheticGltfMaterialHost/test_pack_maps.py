import random
import unittest
from PackMaps import pack_metal_rough,pack_occlusion

class PackMapsTests(unittest.TestCase):
    def test_endpoints(self):
        source=bytes((0,255,255,12,255,0,0,42))
        self.assertEqual(pack_metal_rough(source,1,1),bytes((255,0,0,0,0,0,0,255)))
        self.assertEqual(pack_metal_rough(source,0,0),bytes((0,0,0,255,0,0,0,255)))
    def test_factors_and_channels(self):
        self.assertEqual(pack_metal_rough(bytes((51,102,204,153)),.5,.5),bytes((102,0,0,204)))
        self.assertEqual(pack_occlusion(bytes((17,22,33,44,255,0,0,0))),bytes((255,17,255,255,255,255,255,255)))
    def test_quantization(self):
        rng=random.Random(1234)
        for _ in range(1000):
            src=bytes(rng.randrange(256) for _ in range(4)); m=rng.random(); r=rng.random()
            dst=pack_metal_rough(src,m,r)
            self.assertLessEqual(abs(dst[0]-src[2]*m),.5000001)
            self.assertLessEqual(abs(dst[3]-(255-src[1]*r)),.5000001)
    def test_invalid(self):
        for factor in (-1,2,float('nan'),float('inf')):
            with self.assertRaises(ValueError): pack_metal_rough(bytes(4),factor,1)
        with self.assertRaises(ValueError): pack_occlusion(bytes(3))
        with self.assertRaises(TypeError): pack_occlusion('rgba')

if __name__=='__main__': unittest.main()
