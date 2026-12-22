import unittest
from pathlib import Path
from SealReleaseV2 import is_seal_artifact


class SealArtifactTests(unittest.TestCase):
    def test_historical_reports_are_not_required_in_new_release(self):
        for name in ("manifest.json", "seal-notes.json", "evidence-vs-r50.json",
                     "verification-vs-r50.json", "verification-vs-r48.json"):
            with self.subTest(name=name):
                self.assertTrue(is_seal_artifact(Path(name)))

    def test_capture_and_run_evidence_remain_required(self):
        for name in ("run.json", "source-comparison.json", "first-level.rgba", "comparison.json"):
            with self.subTest(name=name):
                self.assertFalse(is_seal_artifact(Path(name)))


if __name__ == "__main__":
    unittest.main()
