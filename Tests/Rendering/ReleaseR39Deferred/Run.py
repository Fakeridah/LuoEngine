"""Run the existing synthetic Deferred ABI regression with the pinned r39 DLL."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

ROOT=Path(__file__).resolve().parents[3]
HERE=Path(__file__).resolve().parent
PACKAGE=ROOT/'Out/release/LuoEngine-preview-20261221-r39'
def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output',type=Path)
    out=parser.parse_args().output.resolve(); out.relative_to(ROOT/'Out')
    registration=json.loads((ROOT/'Out/ReleaseR39RenderingRegistration-20261221-01/registration.json').read_text())
    def verify():
        for name,sha in registration['inputs'].items():
            if digest(ROOT/name)!=sha.upper(): raise ValueError('Input changed: '+name)
        manifest=PACKAGE/'package-manifest.json'
        if digest(manifest)!='28F02D9B3C27CC764CB57CD0252796E96A3E1477C6E3D7E7E954B806804AE61E':
            raise ValueError('Package manifest changed')
        data=json.loads(manifest.read_text(encoding='utf-8-sig'))
        if data['sourceSnapshotManifestSha256'].upper()!='7B94DD8E01060A54E9878E2274971D1A2BB198EA8E6B06D343BF7593156F8225':
            raise ValueError('Source snapshot changed')
        for item in data['files']:
            path=(PACKAGE/item['path']).resolve(); path.relative_to(PACKAGE)
            if digest(path)!=item['sha256'].upper(): raise ValueError('Package changed: '+str(path))
        return len(data['files'])
    def inputs():
        folders=[HERE,ROOT/'Tests/Rendering/ProductionDeferred',ROOT/'Engine/Native/include']
        paths=[p for folder in folders for p in folder.rglob('*') if p.is_file() and '__pycache__' not in p.parts]
        paths.extend((ROOT/'Engine/Native/src').glob('*.h'))
        return {p.relative_to(ROOT).as_posix():digest(p) for p in sorted(paths)}
    count=verify(); before=inputs()
    out.mkdir(parents=True,exist_ok=False)
    report={'passed':False,'verifiedPackageFiles':count,'inputs':before,'steps':[]}
    def run(label,cmd):
        with (out/(label+'.log')).open('wb') as log:
            p=subprocess.run([str(x) for x in cmd],cwd=ROOT,stdout=log,stderr=subprocess.STDOUT)
        report['steps'].append({'name':label,'exitCode':p.returncode})
        if p.returncode: raise RuntimeError(label+' failed')
    try:
        stage=out/'source'
        for name in before:
            if not name.startswith('Engine/Native/'): continue
            dst=stage/name; dst.parent.mkdir(parents=True,exist_ok=True); shutil.copyfile(ROOT/name,dst)
        native=stage/'Out/native/Release'; native.mkdir(parents=True)
        shutil.copyfile(ROOT/'Out/native/Release/LuoNative.lib',native/'LuoNative.lib')
        shutil.copyfile(PACKAGE/'LuoNative.dll',native/'LuoNative.dll')
        vswhere=Path(os.environ['ProgramFiles(x86)'])/'Microsoft Visual Studio/Installer/vswhere.exe'
        vs=subprocess.check_output([str(vswhere),'-latest','-products','*','-requires',
            'Microsoft.VisualStudio.Component.VC.Tools.x86.x64','-property','installationPath'],text=True).strip()
        cmake=Path(vs)/'Common7/IDE/CommonExtensions/Microsoft/CMake/CMake/bin/cmake.exe'
        build=out/'build'
        run('configure',[cmake,'-S',ROOT/'Tests/Rendering/ProductionDeferred','-B',build,
                         '-G','Visual Studio 17 2022','-A','x64','-DLUO_SNAPSHOT='+stage.as_posix()])
        run('build',[cmake,'--build',build,'--config','Release'])
        binary=build/'Release'
        if digest(binary/'LuoNative.dll')!=digest(PACKAGE/'LuoNative.dll'): raise ValueError('Native DLL mismatch')
        capture=out/'rgba';capture.mkdir()
        run('gpu',[binary/'LuoProductionDeferred.exe',PACKAGE/'Shaders',capture])
        run('compare',[sys.executable,'-B',ROOT/'Tests/Rendering/ProductionDeferred/CompareReadbacks.py',capture,out/'png'])
        run('archive-compare',[sys.executable,'-B',ROOT/'Tests/Rendering/ProductionDeferred/CompareRelease.py',
                               capture,out/'archive-comparison.json'])
        report['nativeSha256']=digest(PACKAGE/'LuoNative.dll')
        report['passed']=True
    except Exception as error:
        report['error']=repr(error)
    finally:
        try:
            verify()
            if inputs()!=before: raise ValueError('Source inputs changed')
        except Exception as error:
            report['passed']=False;report['verificationError']=repr(error)
        (out/'run.json').write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
    print(json.dumps({k:report[k] for k in ('passed','verifiedPackageFiles','steps')}))
    return 0 if report['passed'] else 1

if __name__=='__main__':
    sys.exit(main())
