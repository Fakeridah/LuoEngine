"""Offline checks for Unity sky reprojection and ambient probe fitting."""
from array import array
import hashlib
import io
import itertools
import math
from pathlib import Path
import tempfile
import unittest

from FitUnityAmbient import basis, fit
from ReprojectUnitySky import NAMES, load_faces, project, sample


class EnvironmentTests(unittest.TestCase):
    def test_bilinear_face_and_projection(self):
        face = ((0, 0, 1), (1, 0, 0), (0, 1, 0),
                array("f", [0, 0, 0, 2, 0, 0, 0, 2, 0, 2, 2, 0]))
        self.assertEqual(sample((0, 0, 1), [face], 2), (1, 1, 0))
        self.assertEqual(sample((-.5, -.5, 1), [face], 2), (0, 0, 0))
        constant = ((0, 0, 1), (1, 0, 0), (0, 1, 0), array("f", [1, 2, 3]*4))
        faces = [constant, ((0, 0, -1), (1, 0, 0), (0, 1, 0), constant[3]),
                 ((1, 0, 0), (0, 0, -1), (0, 1, 0), constant[3]),
                 ((-1, 0, 0), (0, 0, 1), (0, 1, 0), constant[3]),
                 ((0, 1, 0), (1, 0, 0), (0, 0, -1), constant[3]),
                 ((0, -1, 0), (1, 0, 0), (0, 0, 1), constant[3])]
        output = io.BytesIO()
        project(2, faces, 8, 4, output)
        self.assertTrue(output.getvalue().startswith(b"#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y 4 +X 8\n"))

    def test_hash_and_basis_validation(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            data = array("f", [0, 0, 0]).tobytes()
            entries = []
            for name in NAMES:
                (root/(name+".f32")).write_bytes(data)
                entries.append({"name": name, "sha256": hashlib.sha256(data).hexdigest(),
                                "forward": dict(zip("xyz", (0, 0, 1))),
                                "right": dict(zip("xyz", (1, 0, 0))),
                                "up": dict(zip("xyz", (0, 1, 0)))})
            metadata = {"formatVersion": 1, "faceSize": 1, "faces": entries}
            size, faces = load_faces(root, metadata)
            self.assertEqual((size, len(faces)), (1, 6))
            entries[0]["sha256"] = "0"*64
            with self.assertRaises(ValueError):
                load_faces(root, metadata)
            entries[0]["sha256"] = hashlib.sha256(data).hexdigest()
            entries[0]["right"] = entries[0]["forward"]
            with self.assertRaises(ValueError):
                load_faces(root, metadata)

    def test_quadratic_fit(self):
        expected = [(i*.01, i*-.02, i*.03) for i in range(9)]
        samples = []
        for x, y, z in itertools.product((-1, 0, 1), repeat=3):
            if x == y == z == 0:
                continue
            length = math.sqrt(x*x+y*y+z*z)
            direction = dict(zip("xyz", (x/length, y/length, z/length)))
            row = basis(direction)
            value = dict(zip("rgb", (sum(row[i]*expected[i][c] for i in range(9)) for c in range(3))))
            samples.append({"direction": direction, "value": value})
        coefficients, residual = fit(samples)
        self.assertLess(residual, 1e-12)
        for i in range(9):
            for c, key in enumerate("xyz"):
                self.assertAlmostEqual(coefficients[i][key], expected[i][c])
        with self.assertRaises(ValueError):
            fit([samples[0]]*9)
        with self.assertRaises(ValueError):
            basis({"x": 0, "y": 0, "z": 0})


if __name__ == "__main__":
    unittest.main()