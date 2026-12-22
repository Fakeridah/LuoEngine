"""Configuration tests for the fixed-view release audit. No GPU is used."""
import contextlib
import importlib.util
import io
from pathlib import Path
import tempfile
import unittest


def load_audit():
    path = Path(__file__).with_name("Run.py")
    spec = importlib.util.spec_from_file_location("fixed_release_audit", path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


class ConfigurationTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.audit = load_audit()

    def setUp(self):
        self.saved = [(obj, {k: getattr(obj, k) for k in
                       ("STAGE", "PACKAGE", "SOURCE_SHA", "PACKAGE_SHA")})
                      for obj in (self.audit, self.audit.release)]

    def tearDown(self):
        for obj, values in self.saved:
            for name, value in values.items():
                setattr(obj, name, value)

    def test_default_keeps_existing_configuration(self):
        before = self.audit.STAGE
        args = self.audit.parse_args(["output"])
        self.audit.configure(args)
        self.assertEqual(self.audit.STAGE, before)
        self.assertIsNone(args.stage)

    def test_explicit_configuration_reaches_package_verifier(self):
        with tempfile.TemporaryDirectory() as tmp:
            stage, package = Path(tmp)/"stage", Path(tmp)/"package"
            args = self.audit.parse_args(["output", "--stage", str(stage), "--package", str(package),
                                          "--source-sha", "a"*64, "--package-sha", "b"*64])
            self.audit.configure(args)
            for obj in (self.audit, self.audit.release):
                self.assertEqual(obj.STAGE, stage.resolve())
                self.assertEqual(obj.PACKAGE, package.resolve())
                self.assertEqual(obj.SOURCE_SHA, "A"*64)
                self.assertEqual(obj.PACKAGE_SHA, "B"*64)
            self.assertIs(self.audit.verify_package.__globals__, self.audit.release.__dict__)

    def test_source_verification_checks_current_for_explicit_snapshots(self):
        stage = Path("snapshot")
        archived = self.audit.source_verify_command(stage, False)
        current = self.audit.source_verify_command(stage, True)
        self.assertEqual(current, archived + ["--check-current"])
        self.assertIn("verify", archived)
        self.assertIn(str(stage), archived)

    def test_partial_and_invalid_hashes_are_rejected(self):
        cases = [
            ["output", "--stage", "stage"],
            ["output", "--stage", "stage", "--package", "package",
             "--source-sha", "z"*64, "--package-sha", "b"*64],
            ["output", "--stage", "stage", "--package", "package",
             "--source-sha", "a"*64, "--package-sha", "b"*63],
        ]
        for args in cases:
            with self.subTest(args=args), contextlib.redirect_stderr(io.StringIO()):
                with self.assertRaises(SystemExit) as error:
                    self.audit.parse_args(args)
                self.assertEqual(error.exception.code, 2)


if __name__ == "__main__":
    unittest.main()
