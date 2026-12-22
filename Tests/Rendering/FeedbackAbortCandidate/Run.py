"""Build and test the isolated feedback rejection candidate against r37 managed libraries."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys

ROOT=Path(__file__).resolve().parents[3]
HERE=Path(__file__).resolve().parent
PACKAGE_SHA='03412E5FE11C7A8B074C48206CAA55C21AE3C4617EB7ECED1B0177A5818C2857'
SOURCE_SHA='52A85A5858446A84FFA16C64CCBA52E2BD21201D2F811B8EFBAEE0266BB4A196'

def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output',type=Path)
    args=parser.parse_args()
    out=args.output.resolve(); out.relative_to(ROOT/'Out')
    package=ROOT/'Out/release/LuoEngine-preview-20261221-r37'
    def verify_package():
        manifest=package/'package-manifest.json'
        if digest(manifest)!=PACKAGE_SHA: raise ValueError('Package manifest changed')
        data=json.loads(manifest.read_text(encoding='utf-8-sig'))
        if data['sourceSnapshotManifestSha256'].upper()!=SOURCE_SHA: raise ValueError('Unexpected package source')
        for item in data['files']:
            p=(package/item['path']).resolve(); p.relative_to(package)
            if digest(p)!=item['sha256'].upper(): raise ValueError('Package changed: '+str(p))
        return len(data['files'])
    def inputs():
        paths=[]
        for folder in (ROOT/'Engine/Native',ROOT/'Engine/ThirdParty/SMAA',HERE):
            paths.extend(p for p in folder.rglob('*') if p.is_file() and
                         not {'bin','obj','__pycache__','.vs'}.intersection(p.relative_to(ROOT).parts))
        return {p.relative_to(ROOT).as_posix():digest(p) for p in sorted(paths)}
    count=verify_package(); before=inputs()
    out.mkdir(parents=True,exist_ok=False)
    report={'passed':False,'packageSha256':PACKAGE_SHA,'sourceSha256':SOURCE_SHA,
            'verifiedPackageFiles':count,'inputs':before,'steps':[]}
    def run(label,command,cwd=ROOT):
        with (out/(label+'.log')).open('wb') as log:
            result=subprocess.run([str(x) for x in command],cwd=cwd,stdout=log,stderr=subprocess.STDOUT)
        report['steps'].append({'name':label,'exitCode':result.returncode})
        if result.returncode: raise RuntimeError(label+' failed')
    try:
        stage=out/'source'
        for name in before:
            if not name.startswith(('Engine/Native/','Engine/ThirdParty/SMAA/')): continue
            dest=stage/name; dest.parent.mkdir(parents=True,exist_ok=True)
            shutil.copyfile(ROOT/name,dest)
        source=stage/'Engine/Native/src/renderer.cpp'
        source.write_text(source.read_text(encoding='utf-8-sig'),encoding='utf-8',newline='\n')
        run('patch-check',['git','apply','--check',HERE/'ProposedFeedbackAbort.patch'],stage)
        run('patch',['git','apply',HERE/'ProposedFeedbackAbort.patch'],stage)
        report['candidateRendererSha256']=digest(source)
        cmake=shutil.which('cmake') or r'D:\WeGameApps\VisualStudio\Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe'
        native=out/'native'
        run('configure',[cmake,'-S',HERE,'-B',native,'-G','Visual Studio 17 2022','-A','x64','-DLUO_ROOT='+stage.as_posix()])
        run('native-build',[cmake,'--build',native,'--config','Release'])
        run('managed-build',['dotnet','build',HERE/'Luo.Rendering.FeedbackAbortCandidate.csproj','-c','Release',
                            '-p:PackageRoot='+str(package),'--artifacts-path',out/'obj','-o',out/'bin'])
        for name in ('Luo.Engine.dll','Luo.Rendering.dll'):
            if digest(out/'bin'/name)!=digest(package/name): raise ValueError('Managed library mismatch: '+name)
        dll=native/'Release/LuoNative.dll'
        report['candidateNativeSha256']=digest(dll)
        run('gpu',['dotnet',out/'bin/Luo.Rendering.FeedbackAbortCandidate.dll',package,out/'capture',dll])
        report['passed']=True
    except Exception as error:
        report['error']=repr(error)
    finally:
        try:
            verify_package()
            if inputs()!=before: raise ValueError('Source inputs changed')
        except Exception as error:
            report['passed']=False; report['verificationError']=repr(error)
        (out/'run.json').write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
    print(json.dumps({k:report[k] for k in ('passed','verifiedPackageFiles','steps')}))
    return 0 if report['passed'] else 1

if __name__=='__main__':
    sys.exit(main())
