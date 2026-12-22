import importlib.util
import tempfile
import unittest
from pathlib import Path

spec = importlib.util.spec_from_file_location('audio_audit', Path(__file__).with_name('Verify.py'))
audit = importlib.util.module_from_spec(spec)
spec.loader.exec_module(audit)


class AudioAuditTests(unittest.TestCase):
    def test_only_direct_script_components_count(self):
        guid = 'a' * 32
        text = (f'--- !u!114 &10\nMonoBehaviour:\n  m_Script: {{fileID: 11500000, guid: {guid}, type: 3}}\n'
                f'--- !u!1001 &11\nPrefabInstance:\n  m_SourcePrefab: {{guid: {guid}}}\n'
                f'--- !u!114 &12\nMonoBehaviour:\n  m_Reference: {{guid: {guid}}}\n')
        self.assertEqual(audit.action_count(text, guid), 1)
        self.assertEqual(audit.action_count(text, 'b' * 32), 0)

    def test_entry_point_declarations_and_calls(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / 'Module.cs').write_text('// PlaySubtitledCue()\npublic void PlaySubtitledCue() {}\n'
                                           'void Use() { PlaySubtitledCue(); }\n', encoding='utf-8')
            (root / 'obj').mkdir()
            (root / 'obj' / 'Generated.cs').write_text('PlaySubtitledCue();', encoding='utf-8')
            self.assertEqual([e['kind'] for e in audit.entry_points(root)], ['declaration', 'reference'])

    def test_complete_fixture_and_missing_meta(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            for name in (*audit.SCENES, audit.META, audit.MANAGER, audit.SUBTITLES):
                path = root / name
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_text('guid: ' + 'a' * 32 if name == audit.META else '', encoding='utf-8')
            game = root / 'game'
            game.mkdir()
            result = audit.audit(root, game)
            self.assertEqual(len(result['scenes']), 4)
            self.assertTrue(all(len(s['sha256']) == 64 for s in result['scenes']))
            (root / audit.META).write_text('invalid', encoding='utf-8')
            with self.assertRaises(ValueError):
                audit.audit(root, game)


if __name__ == '__main__':
    unittest.main()
