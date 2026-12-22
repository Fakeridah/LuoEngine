"""Check pinned static material scalars and their first-level bindings."""
import copy
import hashlib
import json
from pathlib import Path
import sys
import unittest

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "Games/LUO/Tools"))
import export_first_level as exporter


class StaticMaterialTests(unittest.TestCase):
    def setUp(self):
        self.raw = json.loads(exporter.SCALARS_SOURCE.read_text(encoding="utf-8-sig"))
        self.level = json.loads((ROOT / "Games/LUO/Levels/FirstLevel.json").read_text(encoding="utf-8-sig"))

    def test_pinned_sample_and_scene(self):
        canonical = json.dumps(self.raw, sort_keys=True, separators=(",", ":")).encode()
        self.assertEqual(hashlib.sha256(canonical).hexdigest(), exporter.SCALARS_SOURCE_SHA256)
        samples = exporter.static_material_scalars(self.raw["sceneSha256"])
        self.assertEqual(len(samples), 6)
        maps = exporter.static_surface_maps(self.raw["sceneSha256"], samples)
        self.assertEqual(set(maps), set(samples))
        for obj in self.level["objects"]:
            if obj["name"] not in samples:
                continue
            self.assertEqual(exporter.mapped_static_material(samples[obj["name"]], obj, maps[obj["name"]]), obj["material"])
            self.assertEqual(obj["properties"]["materialStatus"], "converted-static-surface")
            self.assertTrue(obj["material"]["normalTexture"])
            self.assertTrue(obj["material"]["metalSmoothTexture"])
            self.assertEqual(obj["material"]["smoothness"], 1)

    def test_surface_scene_mismatch_is_rejected(self):
        samples = exporter.static_material_scalars(self.raw["sceneSha256"])
        with self.assertRaises(ValueError):
            exporter.static_surface_maps("0" * 64, samples)

    def test_surface_scalar_mismatch_is_rejected(self):
        samples = exporter.static_material_scalars(self.raw["sceneSha256"])
        samples["Cube (1)"]["metallic"] = .5
        with self.assertRaises(ValueError):
            exporter.static_surface_maps(self.raw["sceneSha256"], samples)

    def test_changed_scene_is_rejected(self):
        with self.assertRaises(ValueError):
            exporter.static_material_scalars("0" * 64)

    def test_changed_transform_is_rejected(self):
        sample = self.raw["objects"][0]
        obj = copy.deepcopy(next(o for o in self.level["objects"] if o["name"] == sample["name"]))
        obj["position"]["x"] += .01
        with self.assertRaises(ValueError):
            exporter.static_material(sample, obj)

    def test_invalid_scalar_is_rejected(self):
        sample = copy.deepcopy(self.raw["objects"][0])
        obj = next(o for o in self.level["objects"] if o["name"] == sample["name"])
        for value in (float("nan"), -1, 2):
            sample["metallic"] = value
            with self.assertRaises(ValueError):
                exporter.static_material(sample, obj)


if __name__ == "__main__":
    unittest.main()
