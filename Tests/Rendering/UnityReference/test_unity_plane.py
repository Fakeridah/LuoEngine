import copy
import hashlib
import json
from pathlib import Path
import unittest

import GenerateUnityPlane as generator

HERE = Path(__file__).resolve().parent


class UnityPlaneTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.raw = (HERE / "UnityBuiltInPlane.json").read_bytes()
        cls.data = json.loads(cls.raw.decode("utf-8-sig"))

    def test_generated_source_matches_capture(self):
        source = HERE.parents[2] / "Engine/Managed/Luo.Rendering/UnityPlaneGeometry.cs"
        generated = generator.generate(self.raw)
        self.assertEqual(generated, source.read_bytes())
        self.assertIn(hashlib.sha256(self.raw).hexdigest().encode(), generated)

    def test_uv_orientation_and_origin(self):
        vertex = self.data["vertices"][0]
        self.assertEqual(vertex["position"]["x"], 5)
        self.assertEqual(vertex["uv"], {"x": 0.0, "y": 0.0})
        self.assertIn(b"0f, 1f),", generator.generate(self.raw))

    def test_reversed_triangle_is_rejected(self):
        data = copy.deepcopy(self.data)
        indices = data["indices"]
        indices[0], indices[1] = indices[1], indices[0]
        with self.assertRaisesRegex(ValueError, "reversed"):
            generator.generate(json.dumps(data).encode())

    def test_invalid_index_is_rejected(self):
        data = copy.deepcopy(self.data)
        data["indices"][0] = -1
        with self.assertRaisesRegex(ValueError, "index"):
            generator.generate(json.dumps(data).encode())

    def test_mirrored_uv_is_rejected(self):
        data = copy.deepcopy(self.data)
        for vertex in data["vertices"]:
            vertex["uv"]["x"] = 1 - vertex["uv"]["x"]
        with self.assertRaisesRegex(ValueError, "UV orientation"):
            generator.generate(json.dumps(data).encode())

    def test_nonfinite_vertex_is_rejected(self):
        data = copy.deepcopy(self.data)
        data["vertices"][0]["position"]["x"] = float("nan")
        with self.assertRaisesRegex(ValueError, "vertex value"):
            generator.generate(json.dumps(data).encode())


if __name__ == "__main__":
    unittest.main()
