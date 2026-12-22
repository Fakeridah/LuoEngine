"""Capture six fixed poses through the published main view and compare references."""
import argparse
import hashlib
import json
import shutil
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
LIBRARIES = ('Luo.Engine.dll','Luo.Rendering.dll','Luo.Runtime.dll','Luo.Physics.dll',
             'Luo.Audio.dll','LUO.Game.dll','LuoNative.dll')


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def load(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('output', type=Path)
    for name in ('stage','package','fixed','unity','reference'):
        p.add_argument('--' + name, required=True, type=Path)
    for name in ('source-sha','package-sha','fixed-manifest-sha'):
        p.add_argument('--' + name, required=True)
    a = p.parse_args()
    for name in ('stage','package','fixed','unity','reference'):
        setattr(a,name,getattr(a,name).resolve())
    out = a.output.resolve()
    out.mkdir(parents=True, exist_ok=False)
    report = {'success':False, 'sourceSha':a.source_sha.upper(), 'packageSha':a.package_sha.upper(),
              'fixedManifestSha':a.fixed_manifest_sha.upper(), 'steps':[]}

    def run(name, command):
        with (out / (name + '.log')).open('wb') as log:
            result = subprocess.run([str(x) for x in command], cwd=ROOT, stdout=log, stderr=subprocess.STDOUT)
        report['steps'].append({'step':name,'exitCode':result.returncode})
        if result.returncode:
            raise RuntimeError(name + ' failed')

    def verify():
        if sha(Path(str(a.stage)+'.sources.json')) != a.source_sha.upper():
            raise ValueError('Source manifest changed')
        manifest = a.package / 'package-manifest.json'
        if sha(manifest) != a.package_sha.upper():
            raise ValueError('Package manifest changed')
        package = load(manifest)
        if package['sourceSnapshotManifestSha256'].upper() != a.source_sha.upper():
            raise ValueError('Package source mismatch')
        for entry in package['files']:
            if sha(a.package / entry['path']) != entry['sha256'].upper():
                raise ValueError('Package file changed: ' + entry['path'])
        fixed_manifest = a.fixed.parent / 'manifest.json'
        if sha(fixed_manifest) != a.fixed_manifest_sha.upper():
            raise ValueError('Fixed reference manifest changed')
        files = load(fixed_manifest)['files']
        inputs = [a.fixed / 'comparison/comparison.json'] + [a.fixed / 'images' / (scene+'-'+view+'.png')
                  for scene in ('Test_A','Test_B','Test_C') for view in ('spawn','detail')]
        for path in inputs:
            key = path.relative_to(ROOT).as_posix()
            if sha(path) != files[key].upper():
                raise ValueError('Fixed reference changed: ' + key)

    verify_source = [sys.executable,'-B',ROOT/'Tests/Rendering/CombinedParity/PrepareProduction.py','verify',a.stage]
    try:
        verify()
        run('source-before',verify_source)
        run('build',['dotnet','build',ROOT/'Tests/Rendering/MainViewReleaseAudit/Luo.Rendering.MainViewReleaseAudit.csproj',
                     '-c','Release','-p:LuoRoot='+str(a.stage),'--artifacts-path',out/'obj','-o',out/'bin'])
        for name in LIBRARIES:
            shutil.copy2(a.package/name,out/'bin'/name)
            if sha(out/'bin'/name) != sha(a.package/name):
                raise ValueError('Copied library changed: ' + name)
        run('capture',['dotnet',out/'bin/Luo.Rendering.MainViewReleaseAudit.dll',a.package/'Games/LUO/LUO.luoproject',
                       a.reference,a.package/'LuoNative.dll',a.package/'Shaders',out/'capture'])
        run('compare',[sys.executable,'-B',ROOT/'Tests/Rendering/MainViewReleaseAudit/Compare.py',
                       '--capture',out/'capture','--fixed',a.fixed,'--unity',a.unity,'--reference',a.reference,
                       '--native',a.package/'LuoNative.dll','--output',out/'comparison.json'])
        report['success'] = True
    except Exception as error:
        report['error'] = repr(error)
    finally:
        try:
            run('source-after',verify_source)
            verify()
        except Exception as error:
            report['success'] = False
            report['finalVerificationError'] = repr(error)
        (out/'run.json').write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
    print(json.dumps(report,indent=2))
    return 0 if report['success'] else 1


if __name__ == '__main__':
    raise SystemExit(main())
