"""Run the temporal resize comparison against a verified published package."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[3]
LIBRARIES = ('Luo.Engine.dll','Luo.Rendering.dll','Luo.Runtime.dll','Luo.Physics.dll',
             'Luo.Audio.dll','LUO.Game.dll','LuoNative.dll')


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('output',type=Path)
    p.add_argument('--stage',required=True,type=Path)
    p.add_argument('--package',required=True,type=Path)
    p.add_argument('--source-sha',required=True)
    p.add_argument('--package-sha',required=True)
    p.add_argument('--renderer-override',type=Path,help='Test a single candidate Renderer.cs against the frozen package')
    a = p.parse_args()
    stage, package, out = a.stage.resolve(), a.package.resolve(), a.output.resolve()
    out.mkdir(parents=True,exist_ok=False)
    report = {'success':False,'sourceSha':a.source_sha.upper(),'packageSha':a.package_sha.upper(),'steps':[]}

    override = a.renderer_override.resolve() if a.renderer_override else None
    override_sha = sha(override) if override else None
    build_options = []
    if override:
        target = ET.Element('Project')
        task = ET.SubElement(target,'Target',{'Name':'UseCandidateRenderer','BeforeTargets':'CoreCompile',
                                              'Condition':"'$(MSBuildProjectName)' == 'Luo.Rendering'"})
        items = ET.SubElement(task,'ItemGroup')
        ET.SubElement(items,'Compile',{'Remove':'Renderer.cs'})
        ET.SubElement(items,'Compile',{'Include':str(override),'Link':'Renderer.cs'})
        targets_path = out/'renderer-override.targets'
        ET.ElementTree(target).write(targets_path,encoding='utf-8',xml_declaration=True)
        build_options.append('-p:CustomAfterMicrosoftCommonTargets='+str(targets_path))
        report['rendererOverrideSha'] = override_sha
        report['rendererOverridePath'] = str(override)

    def run(name, command):
        with (out/(name+'.log')).open('wb') as log:
            result = subprocess.run([str(x) for x in command],cwd=ROOT,stdout=log,stderr=subprocess.STDOUT)
        report['steps'].append({'step':name,'exitCode':result.returncode})
        if result.returncode:
            raise RuntimeError(name+' failed')

    def verify():
        if sha(Path(str(stage)+'.sources.json')) != a.source_sha.upper():
            raise ValueError('Source manifest changed')
        manifest = package/'package-manifest.json'
        if sha(manifest) != a.package_sha.upper():
            raise ValueError('Package manifest changed')
        data = json.loads(manifest.read_text(encoding='utf-8-sig'))
        if data['sourceSnapshotManifestSha256'].upper() != a.source_sha.upper():
            raise ValueError('Package source mismatch')
        for entry in data['files']:
            if sha(package/entry['path']) != entry['sha256'].upper():
                raise ValueError('Package file changed: '+entry['path'])
        report['verifiedPackageFiles'] = len(data['files'])

    source_verify = [sys.executable,'-B',ROOT/'Tests/Rendering/CombinedParity/PrepareProduction.py','verify',stage]
    try:
        verify()
        run('source-before',source_verify)
        run('build',['dotnet','build',ROOT/'Tests/Rendering/TemporalResizeReleaseAudit/Luo.Rendering.TemporalResizeReleaseAudit.csproj',
                     '-c','Release','-p:LuoRoot='+str(stage),'--artifacts-path',out/'obj','-o',out/'bin',*build_options])
        for name in LIBRARIES:
            if override and name=='Luo.Rendering.dll':
                report['candidateRenderingAssemblySha'] = sha(out/'bin'/name)
                continue
            shutil.copy2(package/name,out/'bin'/name)
            if sha(out/'bin'/name) != sha(package/name):
                raise ValueError('Copied library changed: '+name)
        run('capture',['dotnet',out/'bin/Luo.Rendering.TemporalResizeReleaseAudit.dll',
                       package/'Games/LUO/LUO.luoproject',package/'LuoNative.dll',package/'Shaders',out/'capture'])
        report['success'] = True
    except Exception as error:
        report['error'] = repr(error)
    finally:
        try:
            run('source-after',source_verify)
            verify()
            if override and sha(override)!=override_sha:
                raise ValueError('Candidate renderer source changed')
        except Exception as error:
            report['success'] = False
            report['finalVerificationError'] = repr(error)
        (out/'run.json').write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
    print(json.dumps(report,indent=2))
    return 0 if report['success'] else 1


if __name__ == '__main__':
    raise SystemExit(main())

