"""Test Unity layer and tag serialization without requiring the Unity editor."""
import struct
import sys
import tempfile
import unittest
from pathlib import Path
import zlib

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parents[3] / "Games/LUO/Tools"))
from export_unity import read_layer_tags
from audit_layer_tags import verify_objects


class LayerTagTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.settings = self.root / "ProjectSettings"
        self.settings.mkdir()
        self.write_tags(["Default", "TestLayer"] + [""] * 30, ["TestTag"])
        self.write_matrix([0xffffffff] * 32)

    def write_tags(self, layers, tags):
        def entries(values):
            return "".join(f"  - {value}\n" for value in values)
        (self.settings / "TagManager.asset").write_text(
            "TagManager:\n  tags:\n" + entries(tags) + "  layers:\n" + entries(layers), encoding="utf-8")

    def write_matrix(self, masks):
        data = struct.pack("<32I", *masks).hex()
        (self.settings / "DynamicsManager.asset").write_text(
            "PhysicsManager:\n  m_LayerCollisionMatrix: " + data + "\n", encoding="utf-8")

    def test_names_and_builtin_tags(self):
        result = read_layer_tags(self.root)
        self.assertEqual(result["layers"], {"0": "Default", "1": "TestLayer"})
        self.assertIn("Untagged", result["tags"])
        self.assertEqual(result["tags"][-1], "TestTag")

    def test_little_endian_and_high_bit(self):
        masks = [0xffffffff] * 32
        masks[0] &= ~(1 << 31)
        masks[31] &= ~1
        self.write_matrix(masks)
        self.assertEqual(read_layer_tags(self.root)["collisionMasks"], masks)

    def test_reject_asymmetric_matrix(self):
        masks = [0xffffffff] * 32
        masks[0] &= ~(1 << 31)
        self.write_matrix(masks)
        with self.assertRaisesRegex(ValueError, "symmetric"):
            read_layer_tags(self.root)

    def test_reject_invalid_matrix_size(self):
        (self.settings / "DynamicsManager.asset").write_text(
            "  m_LayerCollisionMatrix: ffff\n", encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "32 little-endian"):
            read_layer_tags(self.root)

    def test_reject_duplicate_layer(self):
        self.write_tags(["Default", "Default"] + [""] * 30, ["TestTag"])
        with self.assertRaisesRegex(ValueError, "unique Unity layer"):
            read_layer_tags(self.root)

    def test_reject_duplicate_builtin_tag(self):
        self.write_tags(["Default"] + [""] * 31, ["Untagged"])
        with self.assertRaisesRegex(ValueError, "duplicate Unity tag"):
            read_layer_tags(self.root)

    def test_reject_missing_layer_slots(self):
        self.write_tags(["Default"] * 31, ["TestTag"])
        with self.assertRaisesRegex(ValueError, "32 unique Unity layer"):
            read_layer_tags(self.root)

    def test_scene_object_and_collider_metadata(self):
        source = "--- !u!1 &42\nGameObject:\n  m_Layer: 1\n  m_TagString: TestTag\n"
        entity = zlib.crc32(b"Scene:42")
        obj = {"id": entity, "layer": 1, "tag": "TestTag", "collider": {"layer": 1}}
        settings = read_layer_tags(self.root)
        self.assertEqual(verify_objects(source, "Scene", [obj], settings)["exportedObjects"], 1)
        obj["collider"]["layer"] = 0
        with self.assertRaisesRegex(ValueError, "Collider layer differs"):
            verify_objects(source, "Scene", [obj], settings)
        obj["tag"] = "Untagged"
        with self.assertRaisesRegex(ValueError, "Layer or tag differs"):
            verify_objects(source, "Scene", [obj], settings)


if __name__ == "__main__":
    unittest.main()
