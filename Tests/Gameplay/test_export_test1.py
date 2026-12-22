"""Check the packaged Test1 diagnostic without requiring the Unity project."""
import hashlib
import importlib.util
import json
from pathlib import Path
import sys
import unittest

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[2]
DATA = ROOT / "Games/LUO/Diagnostics/Test1"
TOOL = ROOT / "Games/LUO/Tools/export_test1.py"
spec = importlib.util.spec_from_file_location("export_test1", TOOL)
module = importlib.util.module_from_spec(spec)
sys.path.insert(0, str(TOOL.parent))
spec.loader.exec_module(module)


class TestDiagnostic(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.scene = json.loads((DATA / "scene.json").read_text(encoding="utf-8"))

    def test_camera_and_hierarchy(self):
        camera = self.scene["camera"]
        self.assertEqual(camera["orthographicSize"], 5)
        self.assertEqual(camera["position"], {"x": 0, "y": 1, "z": -10})
        planes = {p["name"]: p for p in self.scene["planes"]}
        self.assertEqual(set(planes), {"Plane (1)", "Plane (11)", "Plane (13)"})
        self.assertAlmostEqual(planes["Plane (11)"]["position"]["y"], 5.1778)
        self.assertEqual(planes["Plane (13)"]["position"]["z"], -4)
        self.assertEqual(planes["Plane (11)"]["surfaceEffect"], "Distort")
        self.assertEqual(planes["Plane (13)"]["surfaceEffect"], "Glitch")
        self.assertEqual(self.scene["text"]["text"], "adsadasd")
        self.assertTrue(planes["Plane (1)"]["material"]["transparent"])
        self.assertEqual(self.scene["video"]["renderMode"], 0)
        self.assertEqual(self.scene["video"]["targetCamera"], camera["sourceId"])
        self.assertEqual(self.scene["video"]["aspectRatioMode"], 2)
        self.assertEqual(self.scene["video"]["timeUpdateMode"], 2)
        self.assertEqual(self.scene["video"]["audioOutputMode"], 2)
        self.assertEqual(self.scene["video"]["playbackSpeed"], 1)

    def test_assets_are_local_and_match_hashes(self):
        refs = [self.scene["video"]["asset"]]
        for plane in self.scene["planes"]:
            refs.extend(t["asset"] for t in plane["material"]["textures"].values())
        for ref in refs:
            name = ref["path"]
            self.assertEqual(Path(name).name, name)
            self.assertEqual(hashlib.sha256((DATA / name).read_bytes()).hexdigest(), ref["sha256"])
        self.assertTrue(self.scene["video"]["loop"])
        self.assertTrue(self.scene["video"]["playOnAwake"])

    def test_level_matches_scene_and_local_assets(self):
        level = json.loads((DATA / "level.json").read_text(encoding="utf-8"))
        self.assertEqual(level["id"], "diagnostic.test1")
        self.assertEqual(level["lightColor"], {axis: self.scene["light"]["colorLinear"][channel]
            for axis, channel in zip("xyz", "rgb")})
        self.assertEqual(level["spawnPosition"], self.scene["camera"]["position"])
        self.assertTrue(level["textureAnisotropy"])
        for plane in self.scene["planes"]:
            for tex in plane["material"]["textures"].values():
                asset = tex["asset"]
                self.assertEqual(level["textureAnisotropy"]["Diagnostics/Test1/" + asset["path"]], asset["anisotropy"])
                self.assertTrue(1 <= asset["anisotropy"] <= 16)
        by_id = {p["sourceId"]: p for p in self.scene["planes"]}
        self.assertEqual(len(level["objects"]), len(by_id))
        for obj in level["objects"]:
            plane = by_id[obj["id"]]
            self.assertEqual(obj["position"], plane["position"])
            self.assertEqual(obj["rotation"], plane["rotation"])
            self.assertEqual(obj["properties"].get("surfaceEffect"), plane["surfaceEffect"])
            for field in ("transparent", "alphaClip", "doubleSided", "alphaCutoff"):
                self.assertEqual(obj["material"][field], plane["material"][field])
            texture = obj["material"]["baseTexture"]
            self.assertTrue((ROOT / "Games/LUO" / texture).is_file())

    def test_rotation_preserves_unit_vectors(self):
        rotated = module.rotate((0, -2**-.5, 2**-.5, 0), (0, 1, 0))
        self.assertAlmostEqual(rotated[0], 0)
        self.assertAlmostEqual(rotated[1], 0)
        self.assertAlmostEqual(rotated[2], -1)


if __name__ == "__main__":
    unittest.main()
