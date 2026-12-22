from pathlib import Path
import hashlib
import json
import re
import sys

if len(sys.argv) != 3:
    raise SystemExit('Usage: Run.py <Unity project root> <new report path>')
root = Path(__file__).resolve().parents[2]
unity = Path(sys.argv[1]).resolve()
output = Path(sys.argv[2]).resolve()
if output.exists():
    raise FileExistsError(output)
movement = unity / 'Assets/Ridah/RidahPlayer/Movement'
source = unity / 'ThirdParty/cstrike15_src-master/game/shared/gamemovement.cpp'
paths = {
    'enginePlayer': root / 'Games/LUO/Movement/SourcePlayer.cs',
    'unityRules': movement / 'GokzMovementRules.cs',
    'unityMovement': movement / 'GokzKzTimerMovement.cs',
    'unitySurfaces': movement / 'GokzSurfaceProperties.cs',
    'unitySurfaceMeta': movement / 'GokzSurfaceProperties.cs.meta',
    'unityVolumes': movement / 'GokzSourceMovementVolumes.cs',
    'unityVolumeMeta': movement / 'GokzSourceMovementVolumes.cs.meta',
    'unityModes': movement / 'GokzModeSettings.cs',
    'sourceFriction': source,
}
scenes = {
    'FirstLevel': ('Assets/_Recovery/0.unity', 'FirstLevel.json'),
    'Test_A': ('Assets/Ridah/GameFramework/Scenes/Test_A.unity', 'Test_A.json'),
    'Test_B': ('Assets/Ridah/GameFramework/Scenes/Test_B.unity', 'Test_B.json'),
    'Test_C': ('Assets/Ridah/GameFramework/Scenes/Test_C.unity', 'Test_C.json'),
}
for name, (original, export) in scenes.items():
    paths[name + 'Unity'] = unity / original
    paths[name + 'Export'] = root / 'Games/LUO/Levels' / export

def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()

before = {name: digest(path) for name, path in paths.items()}
contents = {name: path.read_text(encoding='utf-8-sig') for name, path in paths.items()}
def guid(key):
    match = re.search(r'^guid: ([0-9a-f]{32})', contents[key], re.M)
    if not match:
        raise ValueError('Missing GUID: ' + key)
    return match.group(1)

def lines_with(key, patterns):
    return {pattern: [i for i, line in enumerate(contents[key].splitlines(), 1) if re.search(pattern, line)]
            for pattern in patterns}

surface_guid, volume_guid = guid('unitySurfaceMeta'), guid('unityVolumeMeta')
scene_counts = {}
for name in scenes:
    original = contents[name + 'Unity']
    exported = json.loads(contents[name + 'Export'])
    objects = exported['objects']
    scene_counts[name] = {
        'directSurfaceComponents': len(re.findall(r'm_Script: \{fileID: 11500000, guid: ' + surface_guid, original)),
        'directVolumeComponents': len(re.findall(r'm_Script: \{fileID: 11500000, guid: ' + volume_guid, original)),
        'directIceOrLadderTags': len(re.findall(r'^  m_TagString: (?:Ice|Ladder)\s*$', original, re.M)),
        'exportIceOrLadderObjects': sum(obj.get('tag') in ('Ice', 'Ladder') for obj in objects),
        'exportSurfaceProperties': sum(any('surface' in k.lower() for k in (obj.get('properties') or {})) for obj in objects),
    }

references = {
    'sourceFriction': lines_with('sourceFriction', [r'CGameMovement::Friction', r'sv_friction.GetFloat', r'control\*friction']),
    'unityMovement': lines_with('unityMovement', [r'private void GroundMove', r'GetSurfaceFriction\(', r'GetSurfaceMaxSpeedFactor\(', r'GetSurfaceJumpFactor\(']),
    'unityRules': lines_with('unityRules', [r'public static Vector3 ApplyFriction', r'public static Vector3 AccelerateCsGo']),
    'enginePlayer': lines_with('enginePlayer', [r'float friction =', r'float drop =', r'private static Vector3 Accelerate', r'float jumpVertical =']),
}
after = {name: digest(path) for name, path in paths.items()}
if before != after:
    raise RuntimeError('Source changed during audit')
report = {
    'task': 'I-MOVEMENT-SURFACE-SOURCE-AUDIT-20261221-01',
    'sources': {name: {'path': str(path), 'sha256': before[name]} for name, path in paths.items()},
    'sceneDirectReferences': scene_counts,
    'references': references,
    'engineSurfaceFieldMentions': len(re.findall(r'SurfaceFriction|SurfaceMaxSpeedFactor|SurfaceJumpFactor|sourceFriction', contents['enginePlayer'])),
    'limits': ['Static source inspection only', 'Direct scene serialization only, no nested prefab or runtime resolution',
               'No claim about runtime surface values or movement parity'],
}
output.write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding='utf-8')
print(json.dumps({'sceneDirectReferences': scene_counts, 'engineSurfaceFieldMentions': report['engineSurfaceFieldMentions']}, ensure_ascii=False))
