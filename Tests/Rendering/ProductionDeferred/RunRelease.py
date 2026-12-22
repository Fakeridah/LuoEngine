"""Run the Deferred GPU regression against the r19 published native library."""
import argparse
import json
import os
import shutil
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / 'Tests/Rendering/FirstLevelReleaseAudit'))
from Run import sha, verify_package
sys.path.insert(0, str(ROOT / 'Tests/Rendering/ReleaseAudit'))
from Inputs import parse_inputs

BASE = ROOT / 'Out/ProductionDeferred-R17-20261221-r02'


def main():
    global STAGE, PACKAGE, SOURCE_SHA, PACKAGE_SHA
    out, STAGE, PACKAGE, SOURCE_SHA, PACKAGE_SHA, explicit = parse_inputs(__doc__)
    out.mkdir(parents=True, exist_ok=False)
    steps = []
    report = {'success': False, 'steps': steps, 'sourceManifestSha256': SOURCE_SHA, 'packageManifestSha256': PACKAGE_SHA}
    verify = [sys.executable, '-B', str(ROOT / 'Tests/Rendering/CombinedParity/PrepareProduction.py'), 'verify', str(STAGE)]
    if explicit:
        verify.append('--check-current')

    def run(name, command):
        with (out / (name + '.log')).open('wb') as log:
            result = subprocess.run([str(x) for x in command], cwd=ROOT, stdout=log, stderr=subprocess.STDOUT)
        steps.append({'step': name, 'arguments': [str(x) for x in command], 'exitCode': result.returncode})
        if result.returncode:
            raise RuntimeError(name + ' failed')

    try:
        if sha(Path(str(STAGE) + '.sources.json')) != SOURCE_SHA:
            raise ValueError('Frozen source changed')
        verify_package()
        run('source-before', verify)
        vswhere = Path(os.environ['ProgramFiles(x86)']) / 'Microsoft Visual Studio/Installer/vswhere.exe'
        vs = subprocess.check_output([str(vswhere), '-latest', '-products', '*', '-requires',
                                      'Microsoft.VisualStudio.Component.VC.Tools.x86.x64', '-property', 'installationPath'],
                                     text=True).strip()
        cmake = Path(vs) / 'Common7/IDE/CommonExtensions/Microsoft/CMake/CMake/bin/cmake.exe'
        build = out / 'build'
        run('configure', [cmake, '-S', ROOT / 'Tests/Rendering/ProductionDeferred', '-B', build,
                          '-G', 'Visual Studio 17 2022', '-A', 'x64', '-DLUO_SNAPSHOT=' + str(STAGE),
                          '-DLUO_NATIVE_DLL=' + str(PACKAGE / 'LuoNative.dll')])
        run('build', [cmake, '--build', build, '--config', 'Release', '--parallel', '8'])
        binary = build / 'Release'
        shutil.copy2(PACKAGE / 'LuoNative.dll', binary / 'LuoNative.dll')
        if sha(binary / 'LuoNative.dll') != sha(PACKAGE / 'LuoNative.dll'):
            raise ValueError('Published DLL copy changed')
        rgba = out / 'rgba'
        rgba.mkdir()
        run('gpu-test', [binary / 'LuoProductionDeferred.exe', PACKAGE / 'Shaders', rgba])
        run('compare', [sys.executable, '-B', ROOT / 'Tests/Rendering/ProductionDeferred/CompareReadbacks.py', rgba, out / 'png'])
        run('all-compare', [sys.executable, '-B', ROOT / 'Tests/Rendering/ProductionDeferred/CompareRelease.py',
                            rgba, out / 'all-readbacks.json'])
        old = json.loads((BASE / 'png/comparison.json').read_text(encoding='utf-8-sig'))['results']
        report['readbacks'] = {path.stem: {'sha256': sha(path), 'sameAsR17':
            (sha(path).lower() == old[path.stem]['rawSha256'].lower()) if path.stem in old else None}
            for path in sorted(rgba.glob('*.rgba'))}
        report['publishedNativeSha256'] = sha(PACKAGE / 'LuoNative.dll')
        report['success'] = True
    except Exception as error:
        report['error'] = repr(error)
    finally:
        try:
            run('source-after', verify)
            verify_package()
        except Exception as error:
            report['success'] = False
            report['finalVerificationError'] = repr(error)
        (out / 'run.json').write_text(json.dumps(report, indent=2) + '\n', encoding='utf-8')
    print(json.dumps(report, indent=2))
    return 0 if report['success'] else 1


if __name__ == '__main__':
    sys.exit(main())
