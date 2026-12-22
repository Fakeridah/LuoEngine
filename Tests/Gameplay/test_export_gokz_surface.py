"""Check root GOKZ surface data in the Unity YAML exporter."""
from pathlib import Path
import tempfile
import unittest

from test_export_gokz_zones import export, doc, go, transform, behaviour, box, PLAYER, RUNTIME, SPAWN, SCRIPTS

SURFACE = "f" * 32


def fixture(fields, *, disabled=False, collider=True, duplicate=False):
    with tempfile.TemporaryDirectory() as directory:
        root = Path(directory)
        scene = doc(29, 2, "RenderSettings:\n  m_AmbientSkyColor: {r: 0.2, g: 0.3, b: 0.4, a: 1}")
        scene += doc(1001, 3, f"PrefabInstance:\n  m_SourcePrefab: {{fileID: 100100000, guid: {PLAYER}, type: 3}}")
        scene += go(10, 1010, "runtime") + transform(1010, 10) + behaviour(3010, 10, RUNTIME, "  levelId: test.surface")
        scene += go(11, 1011, "spawn") + transform(1011, 11) + behaviour(3011, 11, SPAWN, "  pointId: start")
        scene += go(12, 1012, "light") + transform(1012, 12)
        scene += doc(108, 3012, """Light:
  m_GameObject: {fileID: 12}
  m_Enabled: 1
  m_Type: 1
  m_Color: {r: 1, g: 1, b: 1, a: 1}
  m_UseColorTemperature: 0
  m_Intensity: 1
  m_Shadows:
    m_Type: 1""")
        scene += go(13, 1013, "floor") + transform(1013, 13)
        if collider:
            scene += box(2013, 13)
        component = behaviour(3013, 13, SURFACE, fields)
        if disabled:
            component = component.replace("m_Enabled: 1", "m_Enabled: 0")
        scene += component
        if duplicate:
            scene += behaviour(4013, 13, SURFACE, fields)
        path = root / "Test_A.unity"
        path.write_text(scene, encoding="utf-8")
        level, _ = export.scene(path, root, {**SCRIPTS, SURFACE: "gokz-surface"}, {}, PLAYER, {"tags": ["Untagged"]})
        return next(obj for obj in level["objects"] if obj["name"] == "floor")["properties"]


class GokzSurfaceExportTests(unittest.TestCase):
    def test_presets_and_disabled_component(self):
        for index, name in enumerate(("Default", "Ice", "Ladder")):
            with self.subTest(name=name):
                self.assertEqual(fixture(f"  preset: {index}\n  overridePreset: 0", disabled=True),
                                 {"surfacePreset": name})

    def test_custom_values_and_clamping(self):
        props = fixture("""  overridePreset: 1
  sourceFriction: -2
  sourceMaxSpeedFactor: 0.5
  sourceJumpFactor: 2
  sourceClimbable: 1""")
        self.assertEqual(props, {"surfaceOverride": "true", "sourceFriction": "0.0",
                                 "sourceMaxSpeedFactor": "0.5", "sourceJumpFactor": "2.0",
                                 "sourceClimbable": "true"})

    def test_unsupported_or_invalid_data_is_rejected(self):
        for fields in ("  preset: 9", "  overridePreset: 2", "  overridePreset: 1\n  sourceFriction: NaN",
                       "  overrideSourceCollisionData: 1", "  sourceOwner: {fileID: 42}",
                       "  overridePreset: 1\n  sourceClimbable: 3"):
            with self.subTest(fields=fields), self.assertRaises(ValueError):
                fixture(fields)
        for options in ({"collider": False}, {"duplicate": True}):
            with self.subTest(options=options), self.assertRaises(ValueError):
                fixture("  preset: 0", **options)


if __name__ == "__main__":
    unittest.main()
