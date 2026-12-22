"""Audit direct Unity cue actions and static game subtitle entry-point references."""
import argparse
import hashlib
import json
import re
from pathlib import Path

SCENES = (
    'Assets/_Recovery/0.unity',
    'Assets/Ridah/GameFramework/Scenes/Test_A.unity',
    'Assets/Ridah/GameFramework/Scenes/Test_B.unity',
    'Assets/Ridah/GameFramework/Scenes/Test_C.unity',
)
META = 'Assets/Ridah/RidahAudio/Scripts/Cues/PlayCueAction.cs.meta'
MANAGER = 'Assets/Ridah/RidahAudio/Scripts/AudioManager.cs'
SUBTITLES = 'Assets/Ridah/RidahAudio/Scripts/Cues/SubtitleManager.cs'


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def action_count(text, guid):
    blocks = re.split(r'(?m)^--- !u!', text)
    script = re.compile(r'(?m)^\s*m_Script:\s*\{[^}\r\n]*\bguid:\s*' + re.escape(guid) + r'\b', re.I)
    return sum(bool(script.search(block)) for block in blocks if block.startswith('114 '))


def entry_points(game):
    found = []
    for path in sorted(game.rglob('*.cs')):
        if any(part.lower() in ('obj', 'bin') for part in path.relative_to(game).parts):
            continue
        for number, line in enumerate(path.read_text(encoding='utf-8-sig').splitlines(), 1):
            if line.lstrip().startswith(('//', '*', '/*')):
                continue
            if re.search(r'\bPlaySubtitledCue\s*\(', line):
                kind = 'declaration' if re.search(r'\bvoid\s+PlaySubtitledCue\s*\(', line) else 'reference'
                found.append({'file': path.relative_to(game).as_posix(), 'line': number, 'kind': kind})
    return found


def audit(unity, game):
    meta = (unity / META).read_text(encoding='utf-8-sig')
    match = re.search(r'(?m)^guid:\s*([0-9a-fA-F]{32})\s*$', meta)
    if not match:
        raise ValueError('Missing PlayCueAction GUID')
    guid = match.group(1)
    scenes = []
    for name in SCENES:
        path = unity / name
        scenes.append({'scene': name, 'sha256': sha(path),
                       'directActions': action_count(path.read_text(encoding='utf-8-sig'), guid)})
    sources = [{'file': name, 'sha256': sha(unity / name)} for name in (META, MANAGER, SUBTITLES)]
    return {'scope': 'Static direct scene MonoBehaviours and lexical game C# references only. '
            'Nested prefabs, reflection, dynamic loading and runtime behavior are unverified.',
            'scriptGuid': guid, 'sources': sources, 'scenes': scenes,
            'gameEntryPoints': entry_points(game)}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--unity-root', type=Path, required=True)
    parser.add_argument('--game-root', type=Path, required=True)
    parser.add_argument('--output', type=Path, required=True)
    args = parser.parse_args()
    result = audit(args.unity_root, args.game_root)
    args.output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    print(json.dumps({'directActions': [s['directActions'] for s in result['scenes']],
                      'gameReferences': sum(e['kind'] == 'reference' for e in result['gameEntryPoints'])}))


if __name__ == '__main__':
    main()
