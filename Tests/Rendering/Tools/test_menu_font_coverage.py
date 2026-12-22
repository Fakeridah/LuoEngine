import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
import zipfile

from VerifyMenuFontCoverage import MENU, COVERAGE, FONT, LICENSE

SCRIPT = Path(__file__).with_name("VerifyMenuFontCoverage.py")


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def write(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(data, encoding="utf-8")


class MenuFontCoverageTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix="LuoFontCoverage-")
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name) / "source"
        self.package = Path(self.temp.name) / "package"
        self.manifest = Path(self.temp.name) / "source.json"
        self.output = Path(self.temp.name) / "result.json"
        write(self.root / MENU, 'MenuFontCoverage.Contains(text) ? "LuoApprovedSans.luofont" : "other"')
        write(self.root / COVERAGE, 'private const string Characters = "A" + "?";\nprivate static readonly int X = 0;')
        font = self.root / FONT
        font.parent.mkdir(parents=True, exist_ok=True)
        with zipfile.ZipFile(font, "w") as archive:
            archive.writestr("manifest.json", json.dumps({"characters": {"65": 1, "63": 2}}))
        write(self.root / LICENSE, "license")
        for name in (FONT, LICENSE):
            dest = self.package / name
            dest.parent.mkdir(parents=True, exist_ok=True)
            dest.write_bytes((self.root / name).read_bytes())
        write(self.manifest, json.dumps({"files": {n: sha(self.root / n) for n in (MENU, COVERAGE, FONT, LICENSE)}}))
        write(self.package / "package-manifest.json", json.dumps({
            "sourceSnapshotManifestSha256": sha(self.manifest),
            "files": [{"path": n, "sha256": sha(self.package / n)} for n in (FONT, LICENSE)]}))

    def run_check(self, package=True):
        command = [sys.executable, "-B", str(SCRIPT), "--root", str(self.root), "--output", str(self.output)]
        if package:
            command += ["--source-manifest", str(self.manifest), "--package", str(self.package)]
        return subprocess.run(command, capture_output=True, text=True, encoding="utf-8", errors="replace")

    def test_selected_package(self):
        result = self.run_check()
        self.assertEqual(result.returncode, 0, result.stderr)
        report = json.loads(self.output.read_text(encoding="utf-8"))
        self.assertTrue(report["packageFilesVerified"])
        self.assertEqual(report["characterCount"], 2)

    def test_missing_package_font(self):
        (self.package / FONT).unlink()
        result = self.run_check()
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("Missing package file", result.stderr)

    def test_coverage_mismatch(self):
        write(self.root / COVERAGE, 'private const string Characters = "A";\nprivate static readonly int X = 0;')
        result = self.run_check(package=False)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("Declared characters differ", result.stderr)

    def test_legacy_snapshot(self):
        write(self.root / MENU, 'return "old.otf";')
        result = self.run_check(package=False)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertFalse(json.loads(self.output.read_text(encoding="utf-8"))["selected"])

    def test_mixed_snapshot(self):
        write(self.root / MENU, 'MenuFontCoverage.Contains(text) ? "LuoApprovedSans.luofont" : "changed"')
        result = self.run_check()
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("Source manifest mismatch", result.stderr)


if __name__ == "__main__":
    unittest.main()
