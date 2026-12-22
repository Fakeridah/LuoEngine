import unittest

from Trace import control_kind, enum_values, parse_node, trace

SCRIPT = "a" * 32
PREFAB = "b" * 32
ENUM = {"LockJump": 0, "Freeze": 10}


class TraceTests(unittest.TestCase):
    def test_enum_only_exposes_control_actions(self):
        values = enum_values("enum Action { LockJump, Other = 4, Freeze, Last }")
        self.assertEqual(values, {"LockJump": 0, "Freeze": 5})
        self.assertEqual(control_kind("4", values), "other")
        self.assertEqual(control_kind("5", values), "freeze")
        self.assertEqual(control_kind(None, values), "unknown")

    def test_component_override_and_removal(self):
        child = (f"--- !u!1 &21\nGameObject:\n  m_IsActive: 1\n"
                 f"--- !u!114 &22\nMonoBehaviour:\n  m_GameObject: {{fileID: 21}}\n"
                 f"  m_Enabled: 1\n  m_Script: {{fileID: 11500000, guid: {SCRIPT}, type: 3}}\n"
                 "  action: 0\n  LockJump: 1\n  freeze: 0\n").encode()
        parent = (f"--- !u!1001 &11\nPrefabInstance:\n    m_Modifications:\n"
                  f"    - target: {{fileID: 22, guid: {PREFAB}, type: 3}}\n"
                  "      propertyPath: action\n      value: 10\n"
                  f"    - target: {{fileID: 21, guid: {PREFAB}, type: 3}}\n"
                  "      propertyPath: m_IsActive\n      value: 0\n"
                  f"    m_RemovedComponents:\n    - {{fileID: 22, guid: {PREFAB}, type: 3}}\n"
                  f"  m_SourcePrefab: {{fileID: 100100000, guid: {PREFAB}, type: 3}}\n").encode()
        nodes = {"root": parse_node(parent, SCRIPT, ENUM), PREFAB: parse_node(child, SCRIPT, ENUM)}
        result = trace(nodes, ["root"], ENUM)["root"]
        self.assertTrue(result[PREFAB]["components"][0]["objectActive"])
        self.assertEqual(result[PREFAB]["components"][0]["action"], "lock-jump")
        instance = result["root"]["instances"][0]
        self.assertEqual([c["value"] for c in instance["changes"]], ["freeze", False])
        self.assertEqual(instance["removed"][0]["target"], [PREFAB, "22"])

    def test_local_stripped_reference(self):
        child = (f"--- !u!114 &22\nMonoBehaviour:\n"
                 f"  m_Script: {{fileID: 11500000, guid: {SCRIPT}, type: 3}}\n  action: 0\n").encode()
        parent = (f"--- !u!114 &32 stripped\nMonoBehaviour:\n"
                  f"  m_CorrespondingSourceObject: {{fileID: 22, guid: {PREFAB}, type: 3}}\n"
                  f"--- !u!1001 &11\nPrefabInstance:\n    m_Modifications:\n"
                  "    - target: {fileID: 32}\n      propertyPath: m_Enabled\n      value: 0\n"
                  f"  m_SourcePrefab: {{fileID: 100100000, guid: {PREFAB}, type: 3}}\n").encode()
        nodes = {"root": parse_node(parent, SCRIPT, ENUM), PREFAB: parse_node(child, SCRIPT, ENUM)}
        changes = trace(nodes, ["root"], ENUM)["root"]["root"]["instances"][0]["changes"]
        self.assertEqual(changes, [{"target": [PREFAB, "22"], "property": "m_Enabled", "value": False}])


if __name__ == "__main__":
    unittest.main()
