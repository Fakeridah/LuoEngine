"""Unit tests for the Unity test-scene material decoder."""
import importlib.util
import math
import tempfile
import unittest
from pathlib import Path

SCRIPT = Path(__file__).resolve().parents[2] / "Games/LUO/Tools/export_unity.py"
spec = importlib.util.spec_from_file_location("export_unity", SCRIPT)
export = importlib.util.module_from_spec(spec)
spec.loader.exec_module(export)


class MaterialColors(unittest.TestCase):
    def test_srgb_transfer(self):
        self.assertEqual(export.srgb_to_linear(0), 0)
        self.assertAlmostEqual(export.srgb_to_linear(0.04045), 0.04045 / 12.92, places=12)
        self.assertAlmostEqual(export.srgb_to_linear(0.5), 0.21404114048223255, places=12)
        self.assertEqual(export.srgb_to_linear(1), 1)
        for value in (-0.1, 1.1, math.inf, math.nan):
            with self.assertRaises(ValueError):
                export.srgb_to_linear(value)

    def test_alpha_and_emission_are_preserved(self):
        with tempfile.TemporaryDirectory() as directory:
            material = Path(directory) / "sample.mat"
            material.write_text(
                "    - _BaseColor: {r: 0.5, g: 0.2, b: 1, a: 0.3}\n"
                "    - _EmissionColor: {r: 2, g: 0.5, b: 0, a: 1}\n", encoding="utf-8")
            result = export.read_material(material)
            self.assertAlmostEqual(result["baseColor"]["x"], 0.21404114048223255)
            self.assertEqual(result["baseColor"]["w"], 0.3)
            self.assertEqual(result["emission"], {"x": 2, "y": 0.5, "z": 0})


if __name__ == "__main__":
    unittest.main()
