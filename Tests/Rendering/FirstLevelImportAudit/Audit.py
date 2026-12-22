"""Audit published first-level static material data against archived Unity samples."""
import argparse
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
PACKAGE = ROOT / 'Out/release/LuoEngine-preview-20261221-r19'
FACTORS = ROOT / 'Out/FirstLevelSurfaceFactors-20261220-r01'
BAKE = ROOT / 'Out/FirstLevelStaticSurface-20261220-r05'
PACKAGE_SHA = '428139C989CAFEA0470CCFC5106F6D69BD700796B40E9A732D2A13CCCCD972E6'
CHANNELS = (('baseMap', 'baseTexture', ('_BaseMap', '_MainTex')),
            ('normalMap', 'normalTexture', ('_BumpMap',)),
            ('metalMap', 'metalSmoothTexture', ('_MetallicGlossMap',)),
            ('occlusionMap', 'occlusionTexture', ('_OcclusionMap',)))


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().lower()


def load(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def audit():
    if sha(PACKAGE / 'package-manifest.json') != PACKAGE_SHA.lower():
        raise ValueError('Package manifest changed')
    package = load(PACKAGE / 'package-manifest.json')
    entries = {f['path'].replace('\\','/'): f['sha256'].lower() for f in package['files']}
    level_name = 'Games/LUO/Levels/FirstLevel.json'
    if sha(PACKAGE / level_name) != entries[level_name]:
        raise ValueError('Published level changed')
    factor_batch, bake_batch = load(FACTORS / 'batch.json'), load(BAKE / 'batch.json')
    if factor_batch['result'] != 'passed' or sha(FACTORS / 'materials.json') != factor_batch['materialsSha256']:
        raise ValueError('Archived material factors changed')
    if bake_batch['result'] != 'passed':
        raise ValueError('Archived bake did not pass')
    for name, expected in bake_batch['mapsSha256'].items():
        if sha(BAKE / 'maps' / name) != expected:
            raise ValueError('Archived bake changed: ' + name)
    factors = {o['name']: o['surfaces'] for o in load(FACTORS / 'materials.json')['objects']}
    bakes = {o['name']: o for o in load(BAKE / 'maps/maps.json')['surfaces']}
    objects = load(PACKAGE / level_name)['objects']
    if len(objects) != 9 or {o['name'] for o in objects} != factors.keys() or factors.keys() != bakes.keys():
        raise ValueError('Unexpected static object set')
    rows, errors = [], []
    for obj in objects:
        name, mat = obj['name'], obj['material']
        if len(factors[name]) != 1:
            raise ValueError('Unexpected material count: ' + name)
        source, baked = factors[name][0], bakes[name]
        issues, channels = [], []
        if source['shaderFamily'] != baked['family']:
            issues.append('shader family')
        if source['hasBaseColor']:
            if any(abs(source['baseColorLinear'][a]-mat['baseColor'][b]) > 1e-6
                   for a,b in zip('rgba','xyzw')):
                issues.append('linear base color')
        if abs(source['metallic']-baked['metallic']) > 1e-6 or abs(source['metallic']-mat.get('metallic',0)) > 1e-6:
            issues.append('metallic factor')
        rough = source['roughness'] if source['hasRoughness'] else 1-source['smoothness']
        if abs(rough-baked['roughness']) > 1e-6:
            issues.append('baked roughness factor')
        expected_smooth = 1 if baked['metalMap'] else 1-rough
        if abs(expected_smooth-mat.get('smoothness',.5)) > 1e-6:
            issues.append('exported smoothness')
        if abs(baked['normalScale']-1) > 1e-6 or abs(mat.get('normalStrength',1)-1) > 1e-6:
            issues.append('baked normal strength')
        for bake_key, target_key, properties in CHANNELS:
            slots = [s for s in source['slots'] if s['property'] in properties and s['present']]
            baked_name, target_name = baked.get(bake_key,''), mat.get(target_key,'')
            if bool(slots) != bool(baked_name) or bool(baked_name) != bool(target_name):
                issues.append(target_key + ' presence')
            for slot in slots:
                if any(abs(slot['scale'][axis]-1)>1e-6 or abs(slot['offset'][axis])>1e-6 for axis in 'xy'):
                    issues.append(slot['property'] + ' UV transform')
            if baked_name and target_name:
                path = 'Games/LUO/' + target_name.replace('\\','/')
                actual = sha(PACKAGE / path)
                if actual != entries.get(path) or actual != bake_batch['mapsSha256'][baked_name]:
                    issues.append(target_key + ' bytes')
                channels.append({'channel':target_key, 'sha256':actual})
        rows.append({'object':name, 'family':source['shaderFamily'], 'channels':channels, 'issues':issues})
        errors.extend(name + ': ' + issue for issue in issues)
    return {'scope':'Published static material fields and archived converted texture bytes',
              'packageManifestSha256':PACKAGE_SHA, 'levelSha256':sha(PACKAGE / level_name),
              'factorBatchSha256':sha(FACTORS / 'batch.json'), 'bakeBatchSha256':sha(BAKE / 'batch.json'),
              'objects':rows, 'issues':errors, 'passed':not errors}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output', type=Path, help='New report file')
    output = parser.parse_args().output
    report = audit()
    with output.open('x',encoding='utf-8') as f:
        json.dump(report,f,indent=2)
        f.write('\n')
    print('Objects', len(report['objects']), 'texture references', sum(len(r['channels']) for r in report['objects']), 'issues', len(report['issues']))
    return int(not report['passed'])


if __name__ == '__main__':
    raise SystemExit(main())
