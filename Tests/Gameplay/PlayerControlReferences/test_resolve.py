import tempfile
import unittest
from pathlib import Path

from Resolve import classify, find_metadata


class ResolveTests(unittest.TestCase):
    def test_metadata_classification(self):
        data = b"fileFormatVersion: 2\nguid: " + b"a" * 32 + b"\nModelImporter:\n"
        result = classify(data, ".FBX", "Assets")
        self.assertEqual(result["extension"], ".fbx")
        self.assertEqual(result["importer"], "ModelImporter")
        self.assertEqual(result["origin"], "Assets")

    def test_only_requested_guids_are_reported(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "one.fbx.meta").write_text("fileFormatVersion: 2\nguid: " + "a" * 32 + "\nModelImporter:\n")
            (root / "two.prefab.meta").write_text("fileFormatVersion: 2\nguid: " + "b" * 32 + "\nPrefabImporter:\n")
            found, paths = find_metadata([("Assets", root)], {"a" * 32, "c" * 32})
            self.assertEqual(len(found["a" * 32]), 1)
            self.assertEqual(found["c" * 32], [])
            self.assertEqual(len(paths), 1)


if __name__ == "__main__":
    unittest.main()
