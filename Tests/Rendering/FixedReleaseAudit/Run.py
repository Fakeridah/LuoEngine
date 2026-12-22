"""Capture fixed views with a same-source readback library and compare Unity."""
import argparse
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / 'Tests/Rendering/FirstLevelReleaseAudit'))
import Run as release
from Run import STAGE, PACKAGE, SOURCE_SHA, PACKAGE_SHA, LIBRARIES, verify_package, sha

OLD = ROOT / 'Out/DeferredR18Scene-20261221-r01'
UNITY = ROOT / 'Tests/Rendering/Captures/UnityFormalFxaa-2026-12-20/Reference'
OLD_REPORT = ROOT / 'Out/UnityParityR18-20261221-r01/comparison.json'


def load(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def parse_args(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output', type=Path)
    parser.add_argument('--stage', type=Path)
    parser.add_argument('--package', type=Path)
    parser.add_argument('--source-sha')
    parser.add_argument('--package-sha')
    args = parser.parse_args(argv)
    values = (args.stage, args.package, args.source_sha, args.package_sha)
    if any(v is not None for v in values):
        if not all(v is not None for v in values):
            parser.error('Provide stage, package, source-sha and package-sha together')
        if not all(re.fullmatch(r'[0-9a-fA-F]{64}', v) for v in values[2:]):
            parser.error('Source and package hashes must be SHA-256 hex values')
    return args


def configure(args):
    global STAGE, PACKAGE, SOURCE_SHA, PACKAGE_SHA
    if args.stage is not None:
        STAGE = release.STAGE = args.stage.resolve()
        PACKAGE = release.PACKAGE = args.package.resolve()
        SOURCE_SHA = release.SOURCE_SHA = args.source_sha.upper()
        PACKAGE_SHA = release.PACKAGE_SHA = args.package_sha.upper()


def source_verify_command(stage, check_current):
    command = [sys.executable, '-B', str(ROOT / 'Tests/Rendering/CombinedParity/PrepareProduction.py'),
               'verify', str(stage)]
    if check_current:
        command.append('--check-current')
    return command


def main(argv=None):
    args = parse_args(argv)
    configure(args)
    out = args.output.resolve()
    out.mkdir(parents=True, exist_ok=False)
    steps = []
    report = {'success': False, 'steps': steps, 'sourceManifestSha256': SOURCE_SHA,
              'packageManifestSha256': PACKAGE_SHA}
    verify = source_verify_command(STAGE, args.stage is not None)

    def run(name, command):
        with (out / (name + '.log')).open('wb') as log:
            result = subprocess.run([str(x) for x in command], cwd=ROOT, stdout=log, stderr=subprocess.STDOUT)
        steps.append({'step': name, 'arguments': [str(x) for x in command], 'exitCode': result.returncode})
        if result.returncode:
            raise RuntimeError(name + ' failed')

    def verify_inputs():
        if sha(Path(str(STAGE) + '.sources.json')) != SOURCE_SHA:
            raise ValueError('Frozen source changed')
        verify_package()
        for path in (STAGE / 'Engine/Shaders').glob('*.hlsl'):
            if sha(path) != sha(PACKAGE / 'Shaders' / path.name):
                raise ValueError('Published shader differs: ' + path.name)
        for scene in 'ABC':
            name = f'Games/LUO/Levels/Test_{scene}.json'
            if sha(STAGE / name) != sha(PACKAGE / name):
                raise ValueError('Published level differs: ' + name)

    try:
        verify_inputs()
        run('source-before', verify)
        vswhere = Path(os.environ['ProgramFiles(x86)']) / 'Microsoft Visual Studio/Installer/vswhere.exe'
        vs = subprocess.check_output([str(vswhere), '-latest', '-products', '*', '-requires',
                                      'Microsoft.VisualStudio.Component.VC.Tools.x86.x64', '-property', 'installationPath'],
                                     text=True).strip()
        cmake = Path(vs) / 'Common7/IDE/CommonExtensions/Microsoft/CMake/CMake/bin/cmake.exe'
        native = out / 'native'
        run('configure', [cmake, '-S', STAGE / 'Tests/Rendering', '-B', native, '-G', 'Visual Studio 17 2022', '-A', 'x64'])
        run('native-build', [cmake, '--build', native, '--config', 'Release', '--target', 'LuoCaptureNative', '--parallel', '8'])
        binary = out / 'bin'
        run('host-build', ['dotnet', 'build', STAGE / 'Tests/Rendering/HostCapture/Luo.Rendering.HostCapture.csproj',
                           '-c', 'Release', '--artifacts-path', out / 'obj', '-o', binary])
        for name in LIBRARIES:
            shutil.copy2(PACKAGE / name, binary / name)
        ref = out / 'reference'
        ref.mkdir()
        shutil.copy2(OLD / 'reference/reference.json', ref / 'reference.json')
        old_report = load(OLD_REPORT)
        for row in old_report['results']:
            stem = row['scene'] + '-' + row['view'] + '.png'
            if sha(UNITY / stem).lower() != row['referenceSha256'] or sha(OLD / 'images' / stem).lower() != row['candidateSha256']:
                raise ValueError('Archived image changed: ' + stem)
            shutil.copy2(UNITY / stem, ref / stem)
        capture = out / 'images'
        readback = native / 'Release/LuoCaptureNative.dll'
        run('capture', ['dotnet', binary / 'Luo.Rendering.HostCapture.dll', STAGE / 'Games/LUO/LUO.luoproject',
                        ref / 'reference.json', readback, STAGE / 'Engine/Shaders', capture, '--strict'])
        run('capture-verify', [sys.executable, '-B', ROOT / 'Tests/Rendering/HostCapture/VerifyHostCapture.py',
                               '--capture', capture, '--root', STAGE, '--reference', ref / 'reference.json',
                               '--export-report', STAGE / 'Games/LUO/Content/export-report.json', '--capture-native', readback,
                               '--physics-native', binary / 'LuoNative.dll', '--game-assembly', binary / 'LUO.Game.dll', '--strict'])
        run('unity-compare', [sys.executable, '-B', ROOT / 'Tests/Rendering/Capture/CompareCaptures.py',
                              '--candidate', capture, '--reference', ref, '--export-report', STAGE / 'Games/LUO/Content/export-report.json',
                              '--levels', STAGE / 'Games/LUO/Levels', '--out', out / 'comparison', '--variant', 'default'])
        rows = load(out / 'comparison/comparison.json')['results']
        old_rows = {(r['scene'],r['view']):r for r in old_report['results']}
        report['views'] = [dict(scene=r['scene'], view=r['view'], meanAbsSrgb=r['meanAbsSrgb'],
                                fractionOverThreshold=r['fractionOverThreshold'],
                                samePngAsR18=r['candidateSha256'] == old_rows[(r['scene'],r['view'])]['candidateSha256'])
                           for r in rows]
        report['success'] = True
    except Exception as error:
        report['error'] = repr(error)
    finally:
        try:
            run('source-after', verify)
            verify_inputs()
        except Exception as error:
            report['success'] = False
            report['finalVerificationError'] = repr(error)
        (out / 'run.json').write_text(json.dumps(report, indent=2) + '\n', encoding='utf-8')
    print(json.dumps(report, indent=2))
    return 0 if report['success'] else 1


if __name__ == '__main__':
    sys.exit(main())
