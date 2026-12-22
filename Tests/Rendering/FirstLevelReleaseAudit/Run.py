"""Capture the published first-level static frame and compare archived references."""
import argparse
import hashlib
import json
import shutil
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / 'Tests/Rendering/Capture'))
from CompareCaptures import read_rgb, write_rgb

STAGE = ROOT / 'Out/PublishSource-ba4be4a135144bd8984b86d4ea759936-stage'
PACKAGE = ROOT / 'Out/release/LuoEngine-preview-20261221-r19'
PREVIOUS = ROOT / 'Out/FirstLevelPathR18-20261221-r02/production'
REFERENCE = ROOT / 'Out/FirstLevelReference-20261220-r05'
SOURCE_SHA = '3787A5970A72ED27DFB2582A69681CBA1AB9379EDE3313505A8ABF1862D975CD'
PACKAGE_SHA = '428139C989CAFEA0470CCFC5106F6D69BD700796B40E9A732D2A13CCCCD972E6'
LIBRARIES = ('Luo.Engine.dll', 'Luo.Rendering.dll', 'Luo.Runtime.dll', 'Luo.Physics.dll',
             'Luo.Audio.dll', 'LUO.Game.dll', 'LuoNative.dll')


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def load(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def verify_package():
    manifest = PACKAGE / 'package-manifest.json'
    if sha(manifest) != PACKAGE_SHA:
        raise ValueError('Package manifest changed')
    data = load(manifest)
    if data['sourceSnapshotManifestSha256'].upper() != SOURCE_SHA:
        raise ValueError('Package source mismatch')
    entries = {item['path'].replace('\\', '/'): item for item in data['files']}
    level_path = 'Games/LUO/Levels/FirstLevel.json'
    paths = set(LIBRARIES) | {'Games/LUO/LUO.luoproject', level_path}
    paths.update(name for name in entries if name.startswith('Shaders/'))
    for obj in load(PACKAGE / level_path)['objects']:
        material = obj.get('material') or {}
        for key in ('baseTexture', 'normalTexture', 'metalSmoothTexture', 'occlusionTexture'):
            if material.get(key):
                paths.add('Games/LUO/' + material[key].replace('\\', '/'))
    for name in sorted(paths):
        path = PACKAGE / name
        if name not in entries or sha(path) != entries[name]['sha256'].upper():
            raise ValueError('Published input mismatch: ' + name)
    return len(paths)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output', type=Path, help='New output directory')
    args = parser.parse_args()
    out = args.output.resolve()
    out.mkdir(parents=True, exist_ok=False)
    steps = []
    report = {'success': False, 'steps': steps, 'sourceManifestSha256': SOURCE_SHA,
              'packageManifestSha256': PACKAGE_SHA}
    verify = [sys.executable, '-B', str(ROOT / 'Tests/Rendering/CombinedParity/PrepareProduction.py'),
              'verify', str(STAGE)]

    def run(name, command):
        with (out / (name + '.log')).open('wb') as log:
            result = subprocess.run([str(x) for x in command], cwd=ROOT, stdout=log, stderr=subprocess.STDOUT)
        steps.append({'step': name, 'arguments': [str(x) for x in command], 'exitCode': result.returncode})
        if result.returncode:
            raise RuntimeError(name + ' failed')

    try:
        if sha(Path(str(STAGE) + '.sources.json')) != SOURCE_SHA:
            raise ValueError('Source manifest changed')
        report['verifiedPublishedInputsBefore'] = verify_package()
        run('source-before', verify)
        binary = out / 'bin'
        run('build', ['dotnet', 'build', ROOT / 'Tests/Rendering/FirstLevelPathAudit/Luo.FirstLevelPathAudit.csproj',
                      '-c', 'Release', '-p:LuoRoot=' + str(STAGE), '--artifacts-path', out / 'obj', '-o', binary])
        for name in LIBRARIES:
            shutil.copy2(PACKAGE / name, binary / name)
        run('capture', ['dotnet', binary / 'Luo.FirstLevelPathAudit.dll', PACKAGE / 'Games/LUO/LUO.luoproject',
                        PACKAGE / 'LuoNative.dll', PACKAGE / 'Shaders', out / 'capture', 'production'])
        current = (out / 'capture/first-level.rgba').read_bytes()
        previous = (PREVIOUS / 'first-level.rgba').read_bytes()
        batch = load(REFERENCE / 'batch.json')
        if sha(REFERENCE / 'unity.png') != batch['artifacts']['unity.png'].upper():
            raise ValueError('Unity reference changed')
        unity = read_rgb(REFERENCE / 'unity.png', 640, 360)
        if len(current) != 640 * 360 * 4 or len(previous) != len(current):
            raise ValueError('Unexpected frame size')
        rgb = bytes(current[i+c] for i in range(0, len(current), 4) for c in range(3))
        diff = [abs(a-b) for a,b in zip(rgb, unity)]
        means = [sum(diff[c::3]) / (640*360) for c in range(3)]
        report['comparison'] = {
            'rgbaIdenticalToR18': current == previous,
            'currentRgbaSha256': hashlib.sha256(current).hexdigest(),
            'r18RgbaSha256': hashlib.sha256(previous).hexdigest(),
            'unityMeanAbsoluteRgb': means, 'unityMeanAbsSrgb': sum(means)/(3*255),
            'unityPixelsOver8': sum(max(diff[i:i+3]) > 8 for i in range(0,len(diff),3)),
            'unityMaxChannelDifference': max(diff), 'unityReferenceSha256': sha(REFERENCE / 'unity.png'),
        }
        write_rgb(out / 'unity-difference-x4.png', 640, 360, bytes(min(255, d*4) for d in diff))
        report['success'] = True
    except Exception as error:
        report['error'] = repr(error)
    finally:
        try:
            run('source-after', verify)
            report['verifiedPublishedInputsAfter'] = verify_package()
        except Exception as error:
            report['success'] = False
            report['finalVerificationError'] = repr(error)
        (out / 'run.json').write_text(json.dumps(report, indent=2) + '\n', encoding='utf-8')
    print(json.dumps(report, indent=2))
    return 0 if report['success'] else 1


if __name__ == '__main__':
    sys.exit(main())
