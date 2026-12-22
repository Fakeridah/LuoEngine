"""Regression tests for the independent first-level reference checks."""
import copy
import json
import unittest
from pathlib import Path

import Verify


class FirstLevelAuditTests(unittest.TestCase):
    def setUp(self):
        self.reference = json.loads(Verify.REFERENCE.read_text(encoding="utf-8"))
        player = self.reference["player"]
        light = self.reference["lights"][0]
        q = light["transform"]["rotation"]
        x, y, z, w = (q[k] for k in "xyzw")
        self.level = {"spawnPosition": player["position"], "spawnRotation": player["rotation"],
                      "lightIntensity": light["intensity"],
                      "lightDirection": {"x": 2*(x*z+w*y), "y": 2*(y*z-w*x), "z": 1-2*(x*x+y*y)},
                      "objects": []}
        for item in self.reference["objects"]:
            obj = {k: copy.deepcopy(item[k]) for k in ("name", "position", "rotation", "scale", "mesh", "visible", "layer", "tag")}
            obj["collider"] = {"kind": item["collider"], "motion": "Static", "sensor": item["sensor"], "layer": item["layer"]}
            if item["collider"] == "Box":
                obj["collider"].update({k: item[k] for k in ("center", "halfExtents")})
            else:
                obj["collider"].update(meshVertices=[{"x": x, "y": 0, "z": z} for x, z in
                    [(-5, -5), (-5, 5), (5, 5), (5, -5)]], meshIndices=[0, 1, 2, 0, 2, 3])
            self.level["objects"].append(obj)

    def test_reference_matches(self):
        self.assertEqual([], Verify.verify(self.level, self.reference))

    def test_detects_changed_spawn_and_geometry(self):
        self.level["spawnPosition"] = {"x": 0, "y": 0, "z": 0}
        self.level["objects"][0]["position"]["x"] += 1
        self.assertGreaterEqual(len(Verify.verify(self.level, self.reference)), 2)

    def test_detects_collider_layer_mismatch(self):
        obj = self.level["objects"][0]
        obj["collider"]["layer"] = (obj["layer"] + 1) % 32
        self.assertTrue(any("collider layer differs" in e for e in Verify.verify(self.level, self.reference)))
        del obj["collider"]["layer"]
        self.assertTrue(any("collider layer differs" in e for e in Verify.verify(self.level, self.reference)))

    def test_package_material_matches_and_detects_corruption(self):
        path = Verify.ROOT / "Games/LUO/Levels/FirstLevel.json"
        level = json.loads(path.read_text(encoding="utf-8-sig"))
        self.assertEqual([], Verify.verify_package_material(level))
        obj = next(o for o in level["objects"]
                   if o["properties"]["materialStatus"] == "resolved-urp-package")
        obj["material"]["baseColor"]["x"] = 0.5
        self.assertTrue(Verify.verify_package_material(level))
        obj["material"]["baseColor"]["x"] = 0.21404114048223255
        obj["properties"]["materialStatus"] = "unresolved-neutral"
        self.assertTrue(Verify.verify_package_material(level))

    def test_detects_invalid_mesh_and_light(self):
        plane = next(o for o in self.level["objects"] if o["collider"]["kind"] == "Mesh")
        plane["collider"]["meshIndices"] = [0, 1, 90]
        self.level["lightDirection"] = {"x": 0, "y": 0, "z": 0}
        self.assertGreaterEqual(len(Verify.verify(self.level, self.reference)), 2)


if __name__ == "__main__":
    unittest.main()
