import math
import unittest
import Audit


def vertex(position, uv):
    return {"position": dict(zip("xyz", position)), "normal": {"x": 0, "y": 0, "z": 1},
            "uv": dict(zip("xy", uv))}


class TangentTests(unittest.TestCase):
    def test_derivatives_recover_axes(self):
        t, b = Audit.derivatives((2, 0, 0), (0, 3, 0), (1, 0), (0, 1))
        self.assertEqual(t, (2, 0, 0))
        self.assertEqual(b, (0, 3, 0))

    def test_degenerate_uv_is_rejected(self):
        with self.assertRaises(ValueError):
            Audit.derivatives((1, 0, 0), (0, 1, 0), (1, 0), (2, 0))

    def test_uv_flip_and_normal_flip(self):
        vertices = [vertex((0, 0, 0), (0, 0)), vertex((1, 0, 0), (1, 0)),
                    vertex((0, 1, 0), (0, 1))]
        for scale in ((1, 1, 1), (2, 3, 4), (-2, 3, 4), (-2, -3, 4)):
            with self.subTest(scale=scale):
                flipped, unchanged = Audit.compare_triangle(vertices, (0, 0, 0, 1), scale)
                self.assertLess(flipped, 1e-12)
                self.assertAlmostEqual(unchanged, 0.8)

    def test_mirrored_uv(self):
        vertices = [vertex((0, 0, 0), (0, 0)), vertex((1, 0, 0), (-1, 0)),
                    vertex((0, 1, 0), (0, 1))]
        flipped, unchanged = Audit.compare_triangle(vertices, (0, 0, 0, 1), (1, 1, 1))
        self.assertLess(flipped, 1e-12)
        self.assertGreater(unchanged, 0.79)

    def test_rotated_frame(self):
        vertices = [vertex((0, 0, 0), (0, 0)), vertex((1, 0, 0), (1, 0)),
                    vertex((0, 1, 0), (0, 1))]
        q = (0, math.sin(0.4), 0, math.cos(0.4))
        flipped, _ = Audit.compare_triangle(vertices, q, (2, 3, 4))
        self.assertLess(flipped, 1e-12)

    def test_generated_geometry_matches_release(self):
        Audit.verify_generated_geometry()


if __name__ == "__main__":
    unittest.main()
