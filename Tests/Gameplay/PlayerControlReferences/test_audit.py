import unittest
from pathlib import Path

from Audit import meta_guid, summarize, walk_root


TARGET = "a" * 32
ONE = "1" * 32
TWO = "2" * 32
MISSING = "3" * 32


def instance(number, guid, extra=""):
    return (f"--- !u!1001 &{number}\nPrefabInstance:\n"
            f"    m_Modifications:\n{extra}"
            f"  m_SourcePrefab: {{fileID: 100100000, guid: {guid}, type: 3}}\n")


def component(number, guid):
    return (f"--- !u!114 &{number}\nMonoBehaviour:\n"
            f"  m_Script: {{fileID: 11500000, guid: {guid}, type: 3}}\n")


class AuditTests(unittest.TestCase):
    def test_script_and_override_references(self):
        data = (component(8, TARGET) + instance(9, ONE,
                f"    - propertyPath: m_Script\n      objectReference: {{guid: {TARGET}}}\n"
                "    m_RemovedComponents:\n    - {fileID: 12}\n"
                "    m_RemovedGameObjects: []\n    m_AddedComponents: []\n")).encode()
        result = summarize(data, TARGET)
        self.assertEqual(result["scriptDocuments"], ["8"])
        self.assertEqual(result["targetMentions"], 2)
        self.assertEqual(result["prefabs"], [ONE])
        self.assertEqual(result["overrideProperties"], 1)
        self.assertEqual(result["removedComponents"], 1)
        self.assertEqual(result["removedObjects"], 0)

    def test_nested_cycle_and_missing_asset(self):
        paths = {Path("root"): instance(1, ONE).encode(),
                 Path("one.prefab"): (instance(2, TWO) + instance(3, MISSING)).encode(),
                 Path("two.prefab"): (instance(4, ONE) + component(5, TARGET)).encode()}
        index = {ONE: Path("one.prefab.meta"), TWO: Path("two.prefab.meta")}
        result = walk_root(Path("root"), index, TARGET, paths.__getitem__)
        self.assertEqual(result["reachablePrefabAssets"], 2)
        self.assertEqual(result["unresolvedPrefabCount"], 1)
        self.assertEqual(result["targetMatches"][0]["id"], TWO)
        self.assertEqual(result["targetMatches"][0]["scriptDocuments"], ["5"])

    def test_missing_source_and_meta(self):
        self.assertEqual(meta_guid(f"fileFormatVersion: 2\nguid: {TARGET}\n".encode()), TARGET)
        result = summarize(b"--- !u!1001 &10\nPrefabInstance:\n", TARGET)
        self.assertEqual(result["missingPrefabSources"], 1)
        with self.assertRaises(ValueError):
            meta_guid(b"fileFormatVersion: 2\n")


if __name__ == "__main__":
    unittest.main()
