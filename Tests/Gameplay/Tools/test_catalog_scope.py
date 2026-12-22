"""Unit tests for saved catalog scope validation."""
import sys
import unittest
from pathlib import Path

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parents[3] / "Games/LUO/Tools"))
from audit_catalog_scope import validate_catalog


class CatalogScopeTests(unittest.TestCase):
    def setUp(self):
        self.source = [
            {"id": "c", "parentId": "", "kind": "category", "playable": False, "scenePath": "", "status": 0},
            {"id": "h", "parentId": "c", "kind": "chapter", "playable": False, "scenePath": "", "status": 0},
            {"id": "l", "parentId": "h", "kind": "level", "playable": False, "scenePath": "Assets/A.unity", "status": 0, "number": "1"},
            {"id": "u", "parentId": "h", "kind": "level", "playable": False, "scenePath": "", "status": 2, "number": "x"},
        ]
        self.runtime = [dict(e, playable=e["id"] == "l") for e in self.source]
        self.project = {"entryLevel": "menu", "levels": {"menu": "menu.json", "l": "level.json"}}

    def validate(self):
        return validate_catalog(self.source, self.runtime, self.project,
                                lambda path: {"id": {"menu.json": "menu", "level.json": "l"}[path]})

    def test_counts_and_registration(self):
        result = self.validate()
        self.assertEqual(result["levelsWithoutScenePath"], 1)
        self.assertEqual(result["withoutSceneNonNumericNumbers"], 1)
        self.assertEqual(result["registeredPlayableLevels"], 1)

    def test_duplicate_source_id(self):
        self.source.append(dict(self.source[0]))
        with self.assertRaisesRegex(ValueError, "duplicate"):
            self.validate()

    def test_changed_export(self):
        self.runtime[2]["status"] = 1
        with self.assertRaisesRegex(ValueError, "Export differs"):
            self.validate()

    def test_invalid_parent(self):
        self.source[2]["parentId"] = "c"
        self.runtime[2]["parentId"] = "c"
        with self.assertRaisesRegex(ValueError, "Invalid parent"):
            self.validate()

    def test_unregistered_playable(self):
        self.runtime[3]["playable"] = True
        with self.assertRaisesRegex(ValueError, "Export differs"):
            self.validate()

    def test_missing_scene(self):
        self.source[2]["scenePath"] = ""
        self.runtime[2]["scenePath"] = ""
        with self.assertRaisesRegex(ValueError, "lacks a published"):
            self.validate()

    def test_wrong_level_file_id(self):
        self.project["levels"]["l"] = "menu.json"
        with self.assertRaisesRegex(ValueError, "does not match"):
            self.validate()

    def test_engine_demonstration_is_separate_from_unity_catalog(self):
        self.project["levels"]["luo.portal-lab"] = "Levels/PortalLab.json"
        result = validate_catalog(self.source, self.runtime, self.project,
            lambda path: {"id": {"menu.json": "menu", "level.json": "l", "Levels/PortalLab.json": "luo.portal-lab"}[path]})
        self.assertEqual(result["registeredPlayableLevels"], 1)
        self.assertEqual(result["registeredDemonstrationLevels"], {"luo.portal-lab": "Levels/PortalLab.json"})
        self.project["levels"]["luo.portal-lab"] = "level.json"
        with self.assertRaisesRegex(ValueError, "Invalid engine demonstration"):
            self.validate()

    def test_recovered_scene_is_registered_separately(self):
        self.project["levels"]["luo.first-level"] = "Levels/FirstLevel.json"
        result = validate_catalog(self.source, self.runtime, self.project,
            lambda path: {"id": {"menu.json": "menu", "level.json": "l",
                                  "Levels/FirstLevel.json": "luo.first-level"}[path]})
        self.assertEqual(result["registeredPlayableLevels"], 1)
        self.assertEqual(result["registeredRecoveredLevels"], {"luo.first-level": "Levels/FirstLevel.json"})
        self.project["levels"]["luo.first-level"] = "level.json"
        with self.assertRaisesRegex(ValueError, "Invalid recovered source"):
            self.validate()


if __name__ == "__main__":
    unittest.main()
