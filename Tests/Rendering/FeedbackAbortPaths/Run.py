"""Check synthetic feedback paths using the pinned isolated native candidate."""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import sys

ROOT=Path(__file__).resolve().parents[3]
HERE=Path(__file__).resolve().parent
def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output',type=Path)
    out=parser.parse_args().output.resolve()
    out.relative_to(ROOT/'Out')
    registration=ROOT/'Out/FeedbackAbortPathsRegistration-20261221-01/registration.json'
    data=json.loads(registration.read_text(encoding='utf-8'))
    def verify():
        for name,sha in data['inputs'].items():
            if digest(ROOT/name)!=sha.upper(): raise ValueError('Input changed: '+name)
        package=ROOT/'Out/release/LuoEngine-preview-20261221-r37'
        manifest=json.loads((package/'package-manifest.json').read_text(encoding='utf-8-sig'))
        for item in manifest['files']:
            p=(package/item['path']).resolve(); p.relative_to(package)
            if digest(p)!=item['sha256'].upper(): raise ValueError('Package changed: '+str(p))
        return len(manifest['files'])
    def sources():
        return {p.relative_to(ROOT).as_posix():digest(p) for p in sorted(HERE.rglob('*'))
                if p.is_file() and '__pycache__' not in p.parts}
    count=verify(); before=sources()
    out.mkdir(parents=True,exist_ok=False)
    report={'passed':False,'verifiedPackageFiles':count,'inputs':before,'steps':[]}
    def run(label,cmd):
        with (out/(label+'.log')).open('wb') as log:
            result=subprocess.run([str(x) for x in cmd],cwd=ROOT,stdout=log,stderr=subprocess.STDOUT)
        report['steps'].append({'name':label,'exitCode':result.returncode})
        if result.returncode: raise RuntimeError(label+' failed')
    try:
        package=ROOT/'Out/release/LuoEngine-preview-20261221-r37'
        native=ROOT/'Out/FeedbackAbortCandidate-20261221-02/native/Release/LuoNative.dll'
        run('build',['dotnet','build',HERE/'Luo.Rendering.FeedbackAbortPaths.csproj','-c','Release',
                     '-p:PackageRoot='+str(package),'--artifacts-path',out/'obj','-o',out/'bin'])
        for name in ('Luo.Engine.dll','Luo.Rendering.dll'):
            if digest(out/'bin'/name)!=digest(package/name): raise ValueError('Managed library mismatch: '+name)
        run('gpu',['dotnet',out/'bin/Luo.Rendering.FeedbackAbortPaths.dll',package,out/'capture',native])
        report['passed']=True
    except Exception as error:
        report['error']=repr(error)
    finally:
        try:
            verify()
            if sources()!=before: raise ValueError('Test sources changed')
        except Exception as error:
            report['passed']=False; report['verificationError']=repr(error)
        (out/'run.json').write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
    print(json.dumps({k:report[k] for k in ('passed','verifiedPackageFiles','steps')}))
    return 0 if report['passed'] else 1

if __name__=='__main__':
    sys.exit(main())
