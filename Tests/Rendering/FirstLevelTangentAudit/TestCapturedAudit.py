import unittest
from CapturedAudit import compare
from TestAudit import vertex


class CapturedTangentTests(unittest.TestCase):
    def test_matching_tangents(self):
        vertices = [vertex((0, 0, 0), (0, 0)), vertex((1, 0, 0), (1, 0)),
                    vertex((0, 1, 0), (0, 1))]
        for v in vertices:
            v["tangent"] = dict(zip("xyzw", (1, 0, 0, 1)))
        for scale in ((1, 1, 1), (-2, 3, 4), (2, 3, 4)):
            self.assertLess(max(compare(vertices, (0, 0, 0, 1), scale)), 1e-12)

    def test_incorrect_handedness_is_detected(self):
        vertices = [vertex((0, 0, 0), (0, 0)), vertex((1, 0, 0), (1, 0)),
                    vertex((0, 1, 0), (0, 1))]
        for v in vertices:
            v["tangent"] = dict(zip("xyzw", (1, 0, 0, -1)))
        self.assertAlmostEqual(compare(vertices, (0, 0, 0, 1), (1, 1, 1))[1], 2)

    def test_invalid_handedness_is_rejected(self):
        vertices = [vertex((0, 0, 0), (0, 0)), vertex((1, 0, 0), (1, 0)),
                    vertex((0, 1, 0), (0, 1))]
        for v in vertices:
            v["tangent"] = dict(zip("xyzw", (1, 0, 0, 0)))
        with self.assertRaises(ValueError):
            compare(vertices, (0, 0, 0, 1), (1, 1, 1))


if __name__ == "__main__":
    unittest.main()
