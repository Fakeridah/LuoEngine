"""Exercise GokzZone export using root-level Unity YAML fixtures."""
import importlib.util
from pathlib import Path
import sys
import tempfile
import unittest

sys.dont_write_bytecode = True
TOOL = Path(__file__).resolve().parents[2] / "Games/LUO/Tools/export_unity.py"
spec = importlib.util.spec_from_file_location("export_unity", TOOL)
export = importlib.util.module_from_spec(spec)
spec.loader.exec_module(export)

RUNTIME, SPAWN, ZONE, PLAYER, GOKZ = (c * 32 for c in "abcde")
SCRIPTS = {RUNTIME: "runtime", SPAWN: "spawn", ZONE: "gokz-zone"}


def doc(kind, ident, body):
    return f"--- !u!{kind} &{ident}\n{body}\n"


def go(ident, transform, name, active=1):
    return doc(1, ident, f"""GameObject:
  m_Name: {name}
  m_Layer: 0
  m_TagString: Untagged
  m_IsActive: {active}""")


def transform(ident, owner, father=0):
    return doc(4, ident, f"""Transform:
  m_GameObject: {{fileID: {owner}}}
  m_LocalPosition: {{x: 1, y: 2, z: 3}}
  m_LocalRotation: {{x: 0, y: 0, z: 0, w: 1}}
  m_LocalScale: {{x: 1, y: 1, z: 1}}
  m_Father: {{fileID: {father}}}""")


def behaviour(ident, owner, script, extra=""):
    return doc(114, ident, f"""MonoBehaviour:
  m_GameObject: {{fileID: {owner}}}
  m_Enabled: 1
  m_Script: {{fileID: 11500000, guid: {script}, type: 3}}
{extra}""")


def box(ident, owner):
    return doc(65, ident, f"""BoxCollider:
  m_GameObject: {{fileID: {owner}}}
  m_Enabled: 1
  m_IsTrigger: 0
  m_Center: {{x: 0, y: 0, z: 0}}
  m_Size: {{x: 2, y: 4, z: 6}}""")


def fixture(zone_types, *, auto_start=0, destination="{fileID: 1500}", father=0, override="", duplicate_script=False):
    with tempfile.TemporaryDirectory() as directory:
        root = Path(directory)
        player = root / "Assets/Ridah/RidahPlayer"
        (player / "Movement").mkdir(parents=True)
        (player / "Prefabs").mkdir()
        (player / "Movement/GokzRuntime.cs.meta").write_text(f"guid: {GOKZ}\n", encoding="utf-8")
        (player / "Prefabs/Player.prefab").write_text(
            behaviour(9, 8, GOKZ, f"  autoStartOnStartZone: {auto_start}"), encoding="utf-8")
        scene = doc(29, 2, """RenderSettings:
  m_AmbientSkyColor: {r: 0.2, g: 0.3, b: 0.4, a: 1}""")
        scene += doc(1001, 3, f"PrefabInstance:\n  m_SourcePrefab: {{fileID: 100100000, guid: {PLAYER}, type: 3}}\n{override}")
        scene += go(10, 1010, "runtime") + transform(1010, 10) + behaviour(3010, 10, RUNTIME, "  levelId: test.zone")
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
        scene += go(500, 1500, "inactive destination", active=0) + transform(1500, 500, father)
        scene += box(2500, 500)
        for i, (zone_type, teleport_type) in enumerate(zone_types):
            owner = 100 + i
            scene += go(owner, 1100+i, f"zone {i}") + transform(1100+i, owner) + box(2100+i, owner)
            if duplicate_script and i == 0:
                scene += behaviour(4000+i, owner, SPAWN)
            scene += behaviour(3100+i, owner, ZONE, f"""  zoneType: {zone_type}
  course: -7
  checkpoint: 4
  teleportDestination: {destination}
  teleportType: {teleport_type}
  teleportDelay: 0.5
  useDestinationAngles: 0
  resetVelocity: 0
  relativeDestination: 1
  reorientPlayer: 1""")
        path = root / "Test_A.unity"
        path.write_text(scene, encoding="utf-8")
        return export.scene(path, root, SCRIPTS, {}, PLAYER, {"tags": ["Untagged"]})


class GokzZoneExportTests(unittest.TestCase):
    def test_all_zone_types_and_inactive_destination(self):
        types = [(i, 0) for i in range(13)] + [(7, i) for i in range(1, 4)]
        level, report = fixture(types)
        objects = {o["name"]: o for o in level["objects"]}
        expected = ["run-start", "run-end", "run-stop", "run-checkpoint", "run-reset",
                    "run-start", "run-end", "teleport", "anti-bhop", "anti-checkpoint",
                    "anti-pause", "anti-jumpstats", "bhop-reset", "teleport", "teleport", "teleport"]
        self.assertEqual([objects[f"zone {i}"]["role"] for i in range(len(types))], expected)
        self.assertEqual(report["counts"]["sensorBox"], len(types))
        target = objects["inactive destination"]
        self.assertIsNone(target["collider"])
        self.assertFalse(target["visible"])
        for i in range(len(types)):
            zone = objects[f"zone {i}"]
            self.assertTrue(zone["collider"]["sensor"])
            self.assertEqual(zone["properties"]["course"], "-7")
        self.assertEqual(objects["zone 0"]["properties"]["autoStart"], "false")
        self.assertEqual(objects["zone 3"]["properties"]["checkpoint"], "4")
        for i, teleport_type in zip((7, 13, 14, 15), ("Normal", "MultiBhop", "SingleBhop", "SequentialBhop")):
            props = objects[f"zone {i}"]["properties"]
            self.assertEqual(props["targetId"], str(target["id"]))
            self.assertEqual(props["teleportType"], teleport_type)
            self.assertEqual(props["teleportDelay"], "0.5")
            self.assertEqual([props[k] for k in ("useDestinationAngles", "resetVelocity", "relativeDestination", "reorientPlayer")],
                             ["false", "false", "true", "true"])

    def test_auto_start_and_null_destination(self):
        level, _ = fixture([(0, 0), (7, 0)], auto_start=1, destination="{fileID: 0}")
        zones = {o["name"]: o for o in level["objects"]}
        self.assertEqual(zones["zone 0"]["properties"]["autoStart"], "true")
        self.assertNotIn("targetId", zones["zone 1"]["properties"])
        self.assertNotIn("inactive destination", zones)

    def test_reject_unsupported_references_and_values(self):
        for args in (
            {"zone_types": [(13, 0)]},
            {"zone_types": [(7, 4)]},
            {"zone_types": [(7, 0)], "destination": "{fileID: 9999}"},
            {"zone_types": [(7, 0)], "destination": f"{{fileID: 1500, guid: {PLAYER}, type: 3}}"},
            {"zone_types": [(7, 0)], "father": 100},
            {"zone_types": [(0, 0)], "override": "      propertyPath: autoStartOnStartZone"},
            {"zone_types": [(0, 0)], "duplicate_script": True},
        ):
            with self.subTest(args=args), self.assertRaises(ValueError):
                fixture(**args)
        with self.assertRaises(ValueError):
            export.unity_bool("  resetVelocity: 2\n", "resetVelocity", True)
        with self.assertRaises(ValueError):
            export.gokz_zone("  zoneType: 7\n  teleportDelay: NaN\n", True)


if __name__ == "__main__":
    unittest.main()
