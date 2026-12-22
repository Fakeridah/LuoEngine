"""Exercise material audit failures on temporary copies of the published inputs."""
import json
from pathlib import Path
import shutil
import tempfile
import unittest
from unittest.mock import patch

import Audit


class ImportAuditTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.package = Path(tmp.name)
        self.level_name = 'Games/LUO/Levels/FirstLevel.json'
        level = Audit.load(Audit.PACKAGE / self.level_name)
        names = {'package-manifest.json', self.level_name}
        for obj in level['objects']:
            for _, key, _ in Audit.CHANNELS:
                if obj['material'].get(key):
                    names.add('Games/LUO/' + obj['material'][key])
        for name in names:
            dest = self.package / name
            dest.parent.mkdir(parents=True,exist_ok=True)
            shutil.copy2(Audit.PACKAGE / name,dest)
        ctx = patch.multiple(Audit, PACKAGE=self.package, PACKAGE_SHA=Audit.PACKAGE_SHA)
        ctx.start()
        self.addCleanup(ctx.stop)

    def publish_level(self, level):
        path = self.package / self.level_name
        path.write_text(json.dumps(level),encoding='utf-8')
        manifest_path = self.package / 'package-manifest.json'
        manifest = Audit.load(manifest_path)
        for item in manifest['files']:
            if item['path'].replace('\\','/') == self.level_name:
                item['sha256'] = Audit.sha(path)
                break
        else:
            self.fail('Level missing from manifest')
        manifest_path.write_text(json.dumps(manifest),encoding='utf-8')
        Audit.PACKAGE_SHA = Audit.sha(manifest_path)

    def test_published_inputs(self):
        self.assertTrue(Audit.audit()['passed'])

    def test_changed_linear_color(self):
        level = Audit.load(self.package / self.level_name)
        level['objects'][0]['material']['baseColor']['x'] = 0
        self.publish_level(level)
        self.assertIn('Cube: linear base color',Audit.audit()['issues'])

    def test_missing_normal(self):
        level = Audit.load(self.package / self.level_name)
        level['objects'][1]['material']['normalTexture'] = ''
        self.publish_level(level)
        self.assertIn('Cube (1): normalTexture presence',Audit.audit()['issues'])

    def test_changed_texture_bytes(self):
        level = Audit.load(self.package / self.level_name)
        path = self.package / 'Games/LUO' / level['objects'][1]['material']['normalTexture']
        path.write_bytes(b'changed')
        self.assertIn('Cube (1): normalTexture bytes',Audit.audit()['issues'])


if __name__ == '__main__':
    unittest.main()
