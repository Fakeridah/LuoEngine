"""Run synthetic renderer checks against the pinned integrated r38 release."""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import sys

ROOT=Path(__file__).resolve().parents[3]
HERE=Path(__file__).resolve().parent
PACKAGE=ROOT/'Out/release/LuoEngine-preview-20261221-r38'
PACKAGE_SHA='3CB192A60F3A73980BB6F7A51155CA1919C2259C9445B5766727B3B6D69767FF'
SOURCE_SHA='9A16E35808A82BD34BEB170736A2165E56BFF39AD71E7777ADEAAF781D36BCF7'

def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output',type=Path)
    out=parser.parse_args().output.resolve()
    out.relative_to(ROOT/'Out')
    registration=json.loads((ROOT/'Out/ReleaseFeedbackVerificationRegistration-20261221-01/registration.json').read_text())
    def verify():
        for name,sha in registration['inputs'].items():
            if digest(ROOT/name)!=sha.upper(): raise ValueError('Input changed: '+name)
        manifest=PACKAGE/'package-manifest.json'
        if digest(manifest)!=PACKAGE_SHA: raise ValueError('Package manifest changed')
        data=json.loads(manifest.read_text(encoding='utf-8-sig'))
        if data['sourceSnapshotManifestSha256'].upper()!=SOURCE_SHA: raise ValueError('Source snapshot mismatch')
        for item in data['files']:
            p=(PACKAGE/item['path']).resolve(); p.relative_to(PACKAGE)
            if digest(p)!=item['sha256'].upper(): raise ValueError('Package changed: '+str(p))
        return len(data['files'])
    def inputs():
        folders=[HERE,ROOT/'Tests/Rendering/FeedbackAbortPaths']
        return {p.relative_to(ROOT).as_posix():digest(p) for folder in folders for p in sorted(folder.rglob('*'))
                if p.is_file() and '__pycache__' not in p.parts}
    count=verify(); before=inputs()
    out.mkdir(parents=True,exist_ok=False)
    report={'passed':False,'packageSha256':PACKAGE_SHA,'sourceSha256':SOURCE_SHA,
            'verifiedPackageFiles':count,'inputs':before,'steps':[]}
    def run(label,cmd):
        with (out/(label+'.log')).open('wb') as log:
            result=subprocess.run([str(x) for x in cmd],cwd=ROOT,stdout=log,stderr=subprocess.STDOUT)
        report['steps'].append({'name':label,'exitCode':result.returncode})
        if result.returncode: raise RuntimeError(label+' failed')
    try:
        for name in ('ReleaseTargetLifecycle','ReleaseRendererRecovery','ReleaseFilterSmoke','ReleaseSyntheticSmoke'):
            run(name,[sys.executable,'-B',ROOT/'Tests/Rendering'/name/'Run.py',out/name,
                      '--package',PACKAGE,'--package-sha',PACKAGE_SHA,'--source-sha',SOURCE_SHA])
        lifecycle=json.loads((out/'ReleaseTargetLifecycle/capture/results.json').read_text())
        if lifecycle['feedbackChangedTarget']: raise ValueError('Feedback changed the target')
        project=ROOT/'Tests/Rendering/FeedbackAbortPaths/Luo.Rendering.FeedbackAbortPaths.csproj'
        run('paths-build',['dotnet','build',project,'-c','Release','-p:PackageRoot='+str(PACKAGE),
                           '--artifacts-path',out/'obj','-o',out/'bin'])
        for name in ('Luo.Engine.dll','Luo.Rendering.dll'):
            if digest(out/'bin'/name)!=digest(PACKAGE/name): raise ValueError('Managed library mismatch: '+name)
        run('paths-gpu',['dotnet',out/'bin/Luo.Rendering.FeedbackAbortPaths.dll',PACKAGE,
                         out/'paths-capture',PACKAGE/'LuoNative.dll'])
        report['passed']=True
    except Exception as error:
        report['error']=repr(error)
    finally:
        try:
            verify()
            if inputs()!=before: raise ValueError('Test inputs changed')
        except Exception as error:
            report['passed']=False; report['verificationError']=repr(error)
        (out/'run.json').write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
    print(json.dumps({k:report[k] for k in ('passed','verifiedPackageFiles','steps')}))
    return 0 if report['passed'] else 1

if __name__=='__main__':
    sys.exit(main())
