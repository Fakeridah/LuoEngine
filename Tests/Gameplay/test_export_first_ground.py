"""Check the first-level ground sample and its binding to the exported scene."""
import copy
import json
from pathlib import Path
import sys
import unittest

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "Games/LUO/Tools"))
import export_first_level as exporter
sys.path.insert(0, str(ROOT / "Tests/FirstLevelAudit"))
import Verify


class GroundColorTests(unittest.TestCase):
    def setUp(self):
        self.sample = json.loads(exporter.GROUND_SOURCE.read_text(encoding="utf-8-sig"))
        self.scene = self.sample["sceneSha256"]
        self.guid = self.sample["sourceMaterialGuid"]
        self.local_id = self.sample["sourceMaterialLocalId"]

    def test_sample_matches_export(self):
        color = exporter.ground_base_color(self.sample, self.scene, "Cube", self.guid, self.local_id)
        level = json.loads((ROOT / "Games/LUO/Levels/FirstLevel.json").read_text(encoding="utf-8-sig"))
        ground = next(o for o in level["objects"] if o["name"] == "Cube")
        self.assertEqual(color, ground["material"]["baseColor"])
        shared = next(o for o in level["objects"] if o["name"] == "Cube (6)")
        self.assertEqual(color, shared["material"]["baseColor"])
        self.assertEqual([], Verify.verify_sampled_ground(level))

    def test_changed_binding_is_rejected(self):
        for scene, name, guid in (("other", "Cube", self.guid), (self.scene, "other", self.guid),
                                  (self.scene, "Cube", "other")):
            with self.assertRaises(ValueError):
                exporter.ground_base_color(self.sample, scene, name, guid, self.local_id)
        with self.assertRaises(ValueError):
            exporter.ground_base_color(self.sample, self.scene, "Cube", self.guid, 1)

    def test_invalid_color_is_rejected(self):
        for value in (float("nan"), -1, 2, .2):
            sample = copy.deepcopy(self.sample)
            sample["baseColorLinear"]["r"] = value
            with self.assertRaises(ValueError):
                exporter.ground_base_color(sample, self.scene, "Cube", self.guid, self.local_id)

    def test_audit_detects_neutral_fallback(self):
        level = json.loads((ROOT / "Games/LUO/Levels/FirstLevel.json").read_text(encoding="utf-8-sig"))
        ground = next(o for o in level["objects"] if o["name"] == "Cube")
        ground["material"]["baseColor"]["x"] = .5
        self.assertTrue(Verify.verify_sampled_ground(level))


if __name__ == "__main__":
    unittest.main()
