import copy
import hashlib
import json
from pathlib import Path
import unittest

import GenerateUnityPrimitives as generator

HERE = Path(__file__).resolve().parent


class UnityPrimitiveTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.raw = (HERE / "UnityBuiltInPrimitives.json").read_bytes()
        cls.data = json.loads(cls.raw.decode("utf-8-sig"))

    def test_generated_source_matches_capture(self):
        source = HERE.parents[2] / "Engine/Managed/Luo.Rendering/UnityPrimitiveGeometry.cs"
        generated = generator.generate(self.raw)
        self.assertEqual(generated, source.read_bytes())
        self.assertIn(hashlib.sha256(self.raw).hexdigest().encode(), generated)

    def test_uv_origin_is_converted(self):
        vertex = self.data["primitives"][0]["vertices"][0]
        self.assertEqual(vertex["uv"], {"x": 0.0, "y": 0.0})
        self.assertIn(b"new(new(0.5f, -0.5f, 0.5f), new(0f, 0f, 1f), 0f, 1f)",
                      generator.generate(self.raw))

    def test_reversed_triangle_is_rejected(self):
        data = copy.deepcopy(self.data)
        indices = data["primitives"][1]["indices"]
        indices[0], indices[1] = indices[1], indices[0]
        with self.assertRaisesRegex(ValueError, "reversed"):
            generator.generate(json.dumps(data).encode())

    def test_invalid_index_is_rejected(self):
        data = copy.deepcopy(self.data)
        data["primitives"][0]["indices"][0] = -1
        with self.assertRaisesRegex(ValueError, "index"):
            generator.generate(json.dumps(data).encode())

    def test_nonfinite_vertex_is_rejected(self):
        data = copy.deepcopy(self.data)
        data["primitives"][0]["vertices"][0]["position"]["x"] = float("nan")
        with self.assertRaisesRegex(ValueError, "vertex value"):
            generator.generate(json.dumps(data).encode())


if __name__ == "__main__":
    unittest.main()
