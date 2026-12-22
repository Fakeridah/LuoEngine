import hashlib
import json
from pathlib import Path
import tempfile
import unittest
from VerifyEvidence import GROUPS, compare, verified_digest

class EvidenceTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.old, self.new = self.root/'old', self.root/'new'
        for base in (self.old, self.new):
            files = {}
            for _, (subdir, pattern, count) in GROUPS.items():
                folder = base/subdir
                folder.mkdir(parents=True)
                for i in range(count):
                    name = ('Test_' if pattern.startswith('Test_') else '') + str(i) + pattern[pattern.rfind('.'):]
                    p = folder/name
                    p.write_bytes(b'frame')
                    files[p.relative_to(self.root).as_posix()] = hashlib.sha256(p.read_bytes()).hexdigest()
            run = base/'run.json'
            run.write_text(json.dumps({'success': True, 'checks': {k:0 for k in GROUPS}}))
            files[run.relative_to(self.root).as_posix()] = hashlib.sha256(run.read_bytes()).hexdigest()
            (base/'manifest.json').write_text(json.dumps({'files':files}))

    def test_identical(self):
        self.assertTrue(compare(self.root, self.new, self.old, True)['passed'])

    def test_changed_but_sealed(self):
        p = self.new/'aa/rgba/0.rgba'
        p.write_bytes(b'changed')
        manifest = self.new/'manifest.json'
        data = json.loads(manifest.read_text())
        data['files'][p.relative_to(self.root).as_posix()] = hashlib.sha256(p.read_bytes()).hexdigest()
        manifest.write_text(json.dumps(data))
        self.assertTrue(compare(self.root, self.new, self.old)['passed'])
        result = compare(self.root, self.new, self.old, True)
        self.assertFalse(result['passed'])
        self.assertEqual(result['differences'], 1)

    def test_unsealed_change_rejected(self):
        p = self.new/'aa/rgba/0.rgba'
        p.write_bytes(b'changed')
        with self.assertRaisesRegex(ValueError, 'Sealed file changed'):
            compare(self.root, self.new, self.old)

    def test_missing_capture_rejected(self):
        (self.new/'aa/rgba/0.rgba').unlink()
        with self.assertRaisesRegex(ValueError, 'Capture set mismatch'):
            compare(self.root, self.new, self.old)

if __name__ == '__main__':
    unittest.main()

