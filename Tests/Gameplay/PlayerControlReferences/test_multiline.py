import unittest

from Audit import summarize
from Trace import parse_node, trace

SCRIPT = "a" * 32
PREFAB = "b" * 32
ENUM = {"LockJump": 0, "Freeze": 10}


class MultilineTests(unittest.TestCase):
    def test_wrapped_source_and_script(self):
        data = (f"--- !u!1001 &1\nPrefabInstance:\n"
                f"  m_SourcePrefab: {{fileID: 123, guid: {PREFAB},\n    type: 3}}\n"
                f"--- !u!114 &2\nMonoBehaviour:\n"
                f"  m_Script: {{fileID: 11500000,\n    guid: {SCRIPT}, type: 3}}\n"
                "  action: 10\n").encode()
        audit = summarize(data, SCRIPT)
        parsed = parse_node(data, SCRIPT, ENUM)
        self.assertEqual(audit["prefabs"], [PREFAB])
        self.assertEqual(audit["scriptDocuments"], ["2"])
        self.assertEqual(parsed["instances"][0][1], PREFAB)
        self.assertEqual(parsed["components"][0]["action"], "freeze")

    def test_wrapped_override_target(self):
        child = (f"--- !u!114 &2\nMonoBehaviour:\n"
                 f"  m_Script: {{fileID: 11500000, guid: {SCRIPT}, type: 3}}\n  action: 0\n").encode()
        parent = (f"--- !u!1001 &1\nPrefabInstance:\n    m_Modifications:\n"
                  f"    - target: {{fileID: 2,\n        guid: {PREFAB}, type: 3}}\n"
                  "      propertyPath: action\n      value: 10\n"
                  f"  m_SourcePrefab: {{fileID: 123, guid: {PREFAB}, type: 3}}\n").encode()
        nodes = {"root": parse_node(parent, SCRIPT, ENUM), PREFAB: parse_node(child, SCRIPT, ENUM)}
        change = trace(nodes, ["root"], ENUM)["root"]["root"]["instances"][0]["changes"][0]
        self.assertEqual(change["value"], "freeze")


if __name__ == "__main__":
    unittest.main()
