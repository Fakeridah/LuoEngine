"""Source guard and routing tests for the F5 release audit. No GPU is used."""
import contextlib
import importlib.util
import io
import json
from pathlib import Path
import sys
import tempfile
import types
import unittest
from unittest import mock


def load_audit():
    here = Path(__file__).resolve().parent
    sys.path.insert(0, str(here))
    spec = importlib.util.spec_from_file_location("fixed_release_orchestrator", here / "RunRelease.py")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


class ReleaseConfigTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.audit = load_audit()

    def test_source_check_includes_current_inputs(self):
        command = self.audit.source_check_command(Path("snapshot"))
        self.assertEqual(command[-3:], ["verify", "snapshot", "--check-current"])

    def test_fixed_runner_receives_explicit_snapshot(self):
        c = types.SimpleNamespace(STAGE=Path("stage"), PACKAGE=Path("package"),
                                  SOURCE_SHA="A"*64, PACKAGE_SHA="B"*64)
        args = self.audit.runner_arguments("fixed", "fixed.py", Path("out"), c)
        self.assertEqual(args, ["fixed.py", "out", "--stage", "stage", "--package", "package",
                                "--source-sha", "A"*64, "--package-sha", "B"*64])
        self.assertEqual(self.audit.runner_arguments("aa", "aa.py", Path("out"), c), ["aa.py", "out"])

    def test_fixed_runner_import_and_configuration(self):
        with tempfile.TemporaryDirectory() as temp, mock.patch.dict(sys.modules), \
             mock.patch.object(sys, "path", list(sys.path)):
            common = self.audit.module("Run", "Tests/Rendering/FirstLevelReleaseAudit/Run.py")
            common.STAGE, common.PACKAGE = Path(temp)/"stage", Path(temp)/"package"
            common.SOURCE_SHA, common.PACKAGE_SHA = "A"*64, "B"*64
            fixed = self.audit.module("fixed_config_test", "Tests/Rendering/FixedReleaseAudit/Run.py")
            argv = self.audit.runner_arguments("fixed", "fixed.py", Path(temp)/"out", common)
            fixed.configure(fixed.parse_args(argv[1:]))
            self.assertIs(fixed.release, common)
            self.assertEqual(fixed.STAGE, common.STAGE)
            self.assertEqual(fixed.PACKAGE, common.PACKAGE)
            self.assertEqual(fixed.SOURCE_SHA, common.SOURCE_SHA)
            self.assertEqual(fixed.PACKAGE_SHA, common.PACKAGE_SHA)

    def test_failed_source_check_prevents_gpu_runners(self):
        c = types.SimpleNamespace(sha=lambda _: "A"*64, verify_package=lambda: 1)
        with tempfile.TemporaryDirectory() as temp:
            out = Path(temp)/"out"
            args = ["run", str(out), "--stage", str(Path(temp)/"stage"),
                    "--package", str(Path(temp)/"package"), "--source-sha", "A"*64,
                    "--package-sha", "B"*64, "--previous-manifest", "previous",
                    "--previous-sha", "C"*64]
            with mock.patch.object(self.audit, "module", return_value=c) as loader, \
                 mock.patch.object(self.audit, "check_source", side_effect=RuntimeError("source changed")), \
                 mock.patch.object(sys, "argv", args), contextlib.redirect_stdout(io.StringIO()):
                self.assertEqual(self.audit.main(), 1)
            self.assertEqual(loader.call_count, 1)
            report = json.loads((out/"run.json").read_text(encoding="utf-8"))
            self.assertFalse(report["success"])
            self.assertEqual(report["checks"], {})


if __name__ == "__main__":
    unittest.main()
