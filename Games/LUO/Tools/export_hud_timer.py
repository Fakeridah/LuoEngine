"""Export the first-level GokzHud timer fields."""
import argparse
import hashlib
import json
from pathlib import Path
import re

import export_unity as unity

GAME = Path(__file__).resolve().parents[1]
SCENE = 'Assets/_Recovery/0.unity'
PREFAB = 'Assets/Ridah/RidahPlayer/Prefabs/Player.prefab'
SCRIPT = 'Assets/Ridah/RidahPlayer/Movement/GokzHud.cs'


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def extract(root):
    pinned = json.loads((GAME / 'Content/first-level-player-spawn-audit.json').read_text(encoding='utf-8-sig'))['sourceSha256']
    sources = {name: digest(root / name) for name in (SCENE, PREFAB, SCRIPT, SCRIPT + '.meta')}
    if any(pinned.get(name) != sources[name] for name in (SCENE, PREFAB)):
        raise ValueError('Pinned first-level scene or player prefab changed')
    guid = unity.file_guid(root / SCRIPT)
    components = [(i, b) for i, (kind, b) in unity.parts(unity.read(root / PREFAB)).items()
                  if kind == 114 and unity.guid(unity.field(b, 'm_Script')) == guid]
    if len(components) != 1 or unity.field(components[0][1], 'm_Enabled') != '1':
        raise ValueError('Expected one enabled GokzHud component')
    if re.search(r'^\s*propertyPath:\s*(preciseTimer|showStoppedTimer)\s*$', unity.read(root / SCENE), re.M):
        raise ValueError('HUD timer scene overrides need explicit mapping')
    ident, block = components[0]

    def boolean(name):
        value = unity.field(block, name)
        if value not in ('0', '1'):
            raise ValueError('Invalid boolean: ' + name)
        return value == '1'

    settings = {'version': 1, 'preciseTimer': boolean('preciseTimer'),
                'showStoppedTimer': boolean('showStoppedTimer')}
    return settings, {'sourceSha256': sources, 'componentFileId': ident, 'settings': settings}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--unity-root', type=Path, required=True)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    settings, audit = extract(args.unity_root.resolve())
    for name, data in (('first-level-hud-timer.json', settings), ('first-level-hud-timer-audit.json', audit)):
        path = GAME / 'Content' / name
        output = json.dumps(data, indent=2) + '\n'
        if args.check:
            if not path.is_file() or path.read_text(encoding='utf-8-sig') != output:
                raise SystemExit('HUD timer export differs: ' + str(path))
        else:
            path.write_text(output, encoding='utf-8', newline='\n')
    print('HUD timer settings ' + ('verified' if args.check else 'exported'))


if __name__ == '__main__':
    main()
