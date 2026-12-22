import hashlib
import importlib.util
import json
import os
from pathlib import Path
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location('audit_demo_guide', ROOT / 'Tools/audit_demo_guide.py')
AUDIT = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(AUDIT)


class DemoGuideTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.out = self.root / 'Out'
        self.guide = self.out / 'FirstVersionDemo-20261221-preview-r27/README.md'
        self.source_id = 'a' * 32
        self.source = self.out / f'PublishSource-{self.source_id}-stage.sources.json'
        self.package = self.out / 'release/LuoEngine-preview-20261221-r27/package-manifest.json'
        self.log = self.out / f'PublishEvidence-{self.source_id}/source-verify.log'
        self.acceptance = self.out / 'PreviewR27Acceptance-20261221-01/batch.json'
        self.delta = self.out / 'PreviewR27Publish-20261221-01/source-delta.json'
        self.player = self.package.parent / 'LuoPlayer.exe'
        for path in (self.source, self.package, self.log, self.player):
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(path.name, encoding='utf-8')
        source_hash = hashlib.sha256(self.source.read_bytes()).hexdigest().upper()
        package_hash = hashlib.sha256(self.package.read_bytes()).hexdigest().upper()
        self.acceptance.parent.mkdir(parents=True)
        self.acceptance.write_text(json.dumps({'status': 'passed', 'sourceManifestSha256': source_hash,
                                              'packageManifestSha256': package_hash}), encoding='utf-8')
        self.delta.parent.mkdir(parents=True)
        self.delta.write_text('{"status":"passed"}', encoding='utf-8')
        self.guide.parent.mkdir(parents=True)
        links = '\n'.join(f'[link]({Path(os.path.relpath(p, self.guide.parent)).as_posix()})'
                          for p in (self.player, self.log, self.acceptance, self.delta))
        self.guide.write_text(f'{links}\n源码清单 SHA-256 为 `{source_hash}`，包清单 SHA-256 为 `{package_hash}`',
                              encoding='utf-8')

    def test_valid(self):
        self.assertEqual(AUDIT.audit(self.guide, self.root)['status'], 'passed')

    def test_missing_link(self):
        with self.guide.open('a', encoding='utf-8') as f:
            f.write('\n[missing](missing.md)')
        self.assertTrue(any('Missing link' in e for e in AUDIT.audit(self.guide, self.root)['errors']))

    def test_changed_manifest(self):
        self.package.write_text('changed', encoding='utf-8')
        self.assertTrue(any('Manifest hash mismatch' in e for e in AUDIT.audit(self.guide, self.root)['errors']))

    def test_failed_acceptance(self):
        data = json.loads(self.acceptance.read_text(encoding='utf-8'))
        data['status'] = 'failed'
        self.acceptance.write_text(json.dumps(data), encoding='utf-8')
        self.assertEqual(AUDIT.audit(self.guide, self.root)['status'], 'failed')

    def test_failed_delta(self):
        self.delta.write_text('{"status":"failed"}', encoding='utf-8')
        self.assertIn('Source delta did not pass', AUDIT.audit(self.guide, self.root)['errors'])

    def test_invalid_json(self):
        self.acceptance.write_text('{', encoding='utf-8')
        self.assertTrue(any('Invalid release evidence' in e for e in AUDIT.audit(self.guide, self.root)['errors']))


if __name__ == '__main__':
    unittest.main()
