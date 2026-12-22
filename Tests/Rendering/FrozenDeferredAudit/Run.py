"""Run the named Deferred checks against a frozen release and its fixed views."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[3]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def load(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('output',type=Path)
    for name in ('stage','release-audit'):
        p.add_argument('--'+name,required=True,type=Path)
    p.add_argument('--source-sha',required=True)
    p.add_argument('--release-manifest-sha',required=True)
    a = p.parse_args()
    stage, release, out = a.stage.resolve(), a.release_audit.resolve(), a.output.resolve()
    out.mkdir(parents=True,exist_ok=False)
    report = {'nativeChecksPassed':False,'legacySceneBaselinePassed':False,'steps':[]}

    def run(name, command, allow_failure=False):
        log = out/(name+'.log')
        with log.open('wb') as f:
            result = subprocess.run([str(x) for x in command],cwd=ROOT,stdout=f,stderr=subprocess.STDOUT)
        report['steps'].append({'step':name,'exitCode':result.returncode})
        if result.returncode and not allow_failure:
            raise RuntimeError(name+' failed')
        return result.returncode

    def verify():
        if sha(Path(str(stage)+'.sources.json')) != a.source_sha.upper():
            raise ValueError('Source manifest changed')
        manifest = release/'manifest.json'
        if sha(manifest) != a.release_manifest_sha.upper():
            raise ValueError('Release audit manifest changed')
        files = load(manifest)['files']
        inputs = [release/'run.json'] + [release/'fixed/images'/('Test_'+s+'-'+v+'.png')
                  for s in 'ABC' for v in ('spawn','detail')]
        for path in inputs:
            key = path.relative_to(ROOT).as_posix()
            if sha(path) != files[key].upper():
                raise ValueError('Release evidence changed: '+key)
        if load(release/'run.json')['sourceManifestSha256'].upper() != a.source_sha.upper():
            raise ValueError('Release audit source mismatch')

    source_verify = [sys.executable,'-B',ROOT/'Tests/Rendering/CombinedParity/PrepareProduction.py','verify',stage]
    try:
        verify()
        run('source-before',source_verify)
        vswhere = Path(os.environ['ProgramFiles(x86)'])/'Microsoft Visual Studio/Installer/vswhere.exe'
        vs = subprocess.check_output([str(vswhere),'-latest','-products','*','-requires',
            'Microsoft.VisualStudio.Component.VC.Tools.x86.x64','-property','installationPath'],text=True).strip()
        cmake = Path(vs)/'Common7/IDE/CommonExtensions/Microsoft/CMake/CMake/bin/cmake.exe'
        build = out/'build'
        run('configure',[cmake,'-S',stage/'Tests/Rendering','-B',build,'-G','Visual Studio 17 2022','-A','x64'])
        run('build',[cmake,'--build',build,'--config','Release','--target','LuoDeferredParity','LuoRenderingTests','--parallel','8'])
        shaders = stage/'Engine/Shaders'
        run('native-test',[build/'Release/LuoRenderingTests.exe',shaders])
        images = out/'images'
        images.mkdir()
        run('capture',[build/'Release/LuoDeferredParity.exe',shaders,images])
        run('parity',[sys.executable,'-B',ROOT/'Tests/Rendering/DeferredHost/VerifyDeferredParity.py','--candidate-dir',images])
        report['nativeChecksPassed'] = True
        code = run('legacy-scene-baseline',[sys.executable,'-B',ROOT/'Tests/Rendering/DeferredSceneHost/VerifyDeferredScene.py',
                   '--candidate-dir',release/'fixed/images'],allow_failure=True)
        report['legacySceneBaselinePassed'] = code == 0
        report['sceneComparison'] = load(out/'legacy-scene-baseline.log')
    except Exception as error:
        report['error'] = repr(error)
    finally:
        try:
            run('source-after',source_verify)
            verify()
        except Exception as error:
            report['finalVerificationError'] = repr(error)
        (out/'run.json').write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
    print(json.dumps(report,indent=2))
    return 0 if report['nativeChecksPassed'] and 'error' not in report and 'finalVerificationError' not in report else 1


if __name__ == '__main__':
    raise SystemExit(main())
