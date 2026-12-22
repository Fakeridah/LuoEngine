"""Run view, video and sampler parity against an isolated bridge candidate."""
import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

from CompareBridgeCandidate import ROOT, candidate_source, load, sha, xml_path


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output', type=Path)
    parser.add_argument('--stage', required=True, type=Path)
    parser.add_argument('--candidate-audit', required=True, type=Path)
    parser.add_argument('--test-inputs', required=True, type=Path)
    parser.add_argument('--source-sha', required=True)
    parser.add_argument('--audit-sha', required=True)
    args = parser.parse_args()
    stage, audit, out = args.stage.resolve(), args.candidate_audit.resolve(), args.output.resolve()
    out.mkdir(parents=True, exist_ok=False)
    report = {'success': False, 'steps': []}
    test_inputs = load(args.test_inputs.resolve())['inputs']
    local_tests = ('Tests/Rendering/TextureFiltering/CMakeLists.txt',
                   'Tests/Rendering/TextureFiltering/TextureFilterCapture.cpp',
                   'Tests/Rendering/TextureFilterBridge/BridgeHost.cs')

    def run(name, command):
        with (out / (name + '.log')).open('wb') as log:
            result = subprocess.run([str(x) for x in command], cwd=ROOT, stdout=log, stderr=subprocess.STDOUT)
        report['steps'].append({'step': name, 'exitCode': result.returncode})
        if result.returncode:
            raise RuntimeError(name + ' failed')

    def verify():
        for name in local_tests:
            if sha(ROOT / name) != test_inputs[name].upper():
                raise ValueError('Local test input changed: ' + name)
        if sha(Path(str(stage) + '.sources.json')) != args.source_sha.upper():
            raise ValueError('Source manifest changed')
        if sha(audit / 'run.json') != args.audit_sha.upper():
            raise ValueError('Candidate audit changed')
        data = load(audit / 'run.json')
        if not data['success'] or data['sourceSha'] != args.source_sha.upper():
            raise ValueError('Candidate audit source mismatch')
        candidate = audit / 'RendererBridge.candidate.cs'
        original = stage / 'Apps/Player/RendererBridge.cs'
        if sha(original) != data['bridgeSourceSha'] or sha(candidate) != data['candidateSha']:
            raise ValueError('Bridge source changed')
        if candidate.read_text(encoding='utf-8') != candidate_source(original.read_text(encoding='utf-8-sig')):
            raise ValueError('Candidate does not match the registered transformation')
        return candidate

    source_verify = [sys.executable, '-B', ROOT / 'Tests/Rendering/CombinedParity/PrepareProduction.py', 'verify', stage]
    try:
        candidate = verify()
        run('source-before', source_verify)
        vswhere = Path(os.environ['ProgramFiles(x86)']) / 'Microsoft Visual Studio/Installer/vswhere.exe'
        vs = subprocess.check_output([str(vswhere), '-latest', '-products', '*', '-requires',
                                      'Microsoft.VisualStudio.Component.VC.Tools.x86.x64',
                                      '-property', 'installationPath'], text=True).strip()
        cmake = Path(vs) / 'Common7/IDE/CommonExtensions/Microsoft/CMake/CMake/bin/cmake.exe'
        native, fixture_build = out / 'native', out / 'fixture-build'
        native_source = out / 'native-source'
        native_source.mkdir()
        for name in local_tests[:2]:
            shutil.copy2(ROOT / name, native_source / Path(name).name)
        run('native-configure', [cmake, '-S', native_source, '-B', native,
                                '-G', 'Visual Studio 17 2022', '-A', 'x64',
                                '-DLUO_ROOT=' + stage.as_posix()])
        run('native-build', [cmake, '--build', native, '--config', 'Release', '--parallel', '8'])
        run('fixture-configure', [cmake, '-S', stage / 'Tests/Rendering', '-B', fixture_build,
                                  '-G', 'Visual Studio 17 2022', '-A', 'x64'])
        run('fixture-build', [cmake, '--build', fixture_build, '--config', 'Release',
                              '--target', 'LuoVideoFixture', '--parallel', '8'])
        test_root = out / 'test-root'
        shaders = test_root / 'Engine/Shaders'
        shutil.copytree(stage / 'Engine/Shaders', shaders)
        fixture = test_root / 'fixture.mp4'
        run('fixture', [fixture_build / 'Release/LuoVideoFixture.exe', fixture])
        capture = native / 'Release/LuoFilterCapture.dll'
        probes = (
            ('views', 'BridgeParity/Program.cs', False, [shaders, capture]),
            ('video', 'VideoBridgeParity/Program.cs', False, [shaders, capture, fixture]),
            ('filters', 'TextureFilterBridge/BridgeHost.cs', True, [shaders, capture, out / 'filter-capture']),
        )
        for name, program, desktop, arguments in probes:
            directory = out / name
            directory.mkdir()
            project = directory / 'Probe.csproj'
            framework = 'net8.0-windows' if desktop else 'net8.0'
            desktop_properties = '<UseWindowsForms>true</UseWindowsForms>' if desktop else ''
            program_path = ROOT / 'Tests/Rendering' / program if desktop else stage / 'Tests/Rendering' / program
            if name == 'views':
                source = program_path.read_text(encoding='utf-8-sig')
                old = '    private sealed class NoPhysics : IPhysicsWorld\n    {\n'
                if source.count(old) != 1:
                    raise ValueError('Unexpected view probe stub')
                source = source.replace(old, old +
                    '        public void SetLayerCollisionMatrix(IReadOnlyList<uint> masks) => throw new NotSupportedException();\n', 1)
                program_path = directory / 'Program.cs'
                program_path.write_text(source, encoding='utf-8')
                report['viewProbeSourceSha'] = sha(program_path)
            project.write_text(f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>{framework}</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><PlatformTarget>x64</PlatformTarget>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks><EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    {desktop_properties}</PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="{xml_path(stage / 'Engine/Managed/Luo.Runtime/Luo.Runtime.csproj')}" />
    <ProjectReference Include="{xml_path(stage / 'Engine/Managed/Luo.Rendering/Luo.Rendering.csproj')}" />
    <Compile Include="{xml_path(program_path)}" />
    <Compile Include="{xml_path(candidate)}" />
  </ItemGroup>
</Project>
''', encoding='utf-8')
            bin_dir = directory / 'bin'
            run(name + '-build', ['dotnet', 'build', project, '-c', 'Release',
                                 '--artifacts-path', directory / 'obj', '-o', bin_dir])
            run(name + '-probe', ['dotnet', bin_dir / 'Probe.dll', *arguments])
        report['candidateSha'] = sha(candidate)
        report['success'] = True
    except Exception as error:
        report['error'] = repr(error)
    finally:
        try:
            run('source-after', source_verify)
            verify()
        except Exception as error:
            report['success'] = False
            report['finalVerificationError'] = repr(error)
        (out / 'run.json').write_text(json.dumps(report, indent=2) + '\n', encoding='utf-8')
    print(json.dumps(report, indent=2))
    return 0 if report['success'] else 1


if __name__ == '__main__':
    raise SystemExit(main())
