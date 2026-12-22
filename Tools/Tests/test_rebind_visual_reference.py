import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

TOOL = Path(__file__).resolve().parents[1] / "RebindVisualReference.py"


class ReferenceRebindTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.ref, self.levels = self.root / "reference", self.root / "levels"
        self.ref.mkdir()
        self.levels.mkdir()
        scenes = []
        for name in ("Test_A", "Test_B", "Test_C"):
            old = {"id": name, "objects": [{"id": 1, "collider": {"layer": 0}}]}
            raw = (json.dumps(old, indent=2, ensure_ascii=False) + "\n").encode()
            scenes.append({"scene": name, "sourceSha256": hashlib.sha256(raw).hexdigest()})
            old["objects"][0].update(layer=0, tag="Untagged")
            (self.levels / (name + ".json")).write_text(json.dumps(old), encoding="utf-8")
            for view in ("spawn", "detail"):
                (self.ref / (name + "-" + view + ".png")).write_bytes(b"reference image")
        (self.ref / "reference.json").write_text(json.dumps({"scenes": scenes}), encoding="utf-8")

    def run_tool(self):
        return subprocess.run([sys.executable, "-B", str(TOOL), "--reference", str(self.ref),
                               "--new-levels", str(self.levels), "--output", str(self.root / "out")],
                              capture_output=True, text=True)

    def test_default_fields_preserve_reference_images(self):
        result = self.run_tool()
        self.assertEqual(result.returncode, 0, result.stderr)
        proof = json.loads((self.root / "out/rebind-proof.json").read_text())
        self.assertEqual(proof["scenes"]["Test_A"]["defaultFieldsAdded"], 2)
        self.assertEqual((self.ref / "Test_A-spawn.png").read_bytes(),
                         (self.root / "out/Test_A-spawn.png").read_bytes())

    def test_nondefault_layer_is_rejected(self):
        path = self.levels / "Test_A.json"
        data = json.loads(path.read_text())
        data["objects"][0]["layer"] = 6
        path.write_text(json.dumps(data), encoding="utf-8")
        self.assertNotEqual(self.run_tool().returncode, 0)

    def test_other_scene_changes_are_rejected(self):
        path = self.levels / "Test_A.json"
        data = json.loads(path.read_text())
        data["objects"][0]["id"] = 2
        path.write_text(json.dumps(data), encoding="utf-8")
        self.assertNotEqual(self.run_tool().returncode, 0)


if __name__ == "__main__":
    unittest.main()
