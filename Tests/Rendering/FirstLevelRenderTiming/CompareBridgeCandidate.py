"""Compare an isolated render-bridge allocation candidate with frozen r47."""
import argparse
import difflib
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
from xml.sax.saxutils import escape

ROOT = Path(__file__).resolve().parents[3]
LIBRARIES = ('Luo.Engine.dll', 'Luo.Rendering.dll', 'Luo.Runtime.dll', 'Luo.Physics.dll',
             'Luo.Audio.dll', 'LUO.Game.dll', 'LuoNative.dll')


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def load(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def replace_once(source, old, new):
    if source.count(old) != 1:
        raise ValueError('Expected one source match: ' + old[:80])
    return source.replace(old, new, 1)


def candidate_source(source):
    source = replace_once(source, '    private readonly Renderer renderer;',
        '    private static readonly Dictionary<string,(SceneVideoTexture Spec,string Path)> EmptyVideoPlan = new(StringComparer.Ordinal);\n'
        '    private readonly Renderer renderer;')
    source = replace_once(source, '        string basePath=Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));',
        '        if (plan.Videos.Count == 0) return EmptyVideoPlan;\n'
        '        string basePath=Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));')
    source = replace_once(source, '    private void SyncTargets(IEnumerable<SceneRenderTarget> requested)\n    {\n',
        '    private void SyncTargets(IEnumerable<SceneRenderTarget> requested)\n    {\n'
        '        if (targets.Count == 0 && requested is IReadOnlyCollection<SceneRenderTarget> { Count: 0 }) return;\n')
    source = replace_once(source, '    private void PruneVideos(Dictionary<string,(SceneVideoTexture Spec,string Path)> desired)\n    {\n',
        '    private void PruneVideos(Dictionary<string,(SceneVideoTexture Spec,string Path)> desired)\n    {\n'
        '        if (videos.Count == 0) return;\n')
    start = source.index('        var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);')
    end = source.index('        if (currentAo != plan.AmbientOcclusion)', start)
    section = source[start:end]
    section = ''.join('    ' + line if line.strip() else line for line in section.splitlines(keepends=True))
    source = source[:start] + (
        '        if (plan.TextureAnisotropy.Count != 0 || currentTextureAnisotropy.Count != 0 ||\n'
        '            plan.TextureFilters.Count != 0 || currentTextureFilters.Count != 0)\n        {\n'
        + section + '        }\n') + source[end:]
    source = replace_once(source, 'SurfaceEffects=features.SurfaceEffects.ToDictionary',
        'SurfaceEffects=features.SurfaceEffects.Count == 0 ? null : features.SurfaceEffects.ToDictionary')
    for field, element, prefix in (
        ('ScreenSprites', 'ScreenSprite', 'ScreenSprites=features.ScreenSprites.Select'),
        ('ScreenTexts', 'ScreenText', 'ScreenTexts=features.ScreenTexts.Select'),
        ('ParticleBatches', 'ParticleBatch', 'ParticleBatches = features.ParticleBatches.Select'),
        ('Decals', 'ProjectedDecal', 'Decals = features.Decals.Select'),
        ('Overlays', 'OverlayObject', 'Overlays = features.Overlays.Select'),
    ):
        replacement = prefix.split('=')[0] + '= features.' + field + '.Count == 0 ? Array.Empty<' + element + '>() : features.' + field + '.Select'
        source = replace_once(source, prefix, replacement)
    return source


def xml_path(path):
    return escape(str(path), {'"': '&quot;'})


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output', type=Path)
    parser.add_argument('--stage', required=True, type=Path)
    parser.add_argument('--package', required=True, type=Path)
    parser.add_argument('--source-sha', required=True)
    parser.add_argument('--package-sha', required=True)
    args = parser.parse_args()
    stage, package, out = args.stage.resolve(), args.package.resolve(), args.output.resolve()
    out.mkdir(parents=True, exist_ok=False)
    report = {'success': False, 'sourceSha': args.source_sha.upper(),
              'packageSha': args.package_sha.upper(), 'steps': []}

    def run(name, command):
        with (out / (name + '.log')).open('wb') as log:
            result = subprocess.run([str(x) for x in command], cwd=ROOT, stdout=log, stderr=subprocess.STDOUT)
        report['steps'].append({'step': name, 'exitCode': result.returncode})
        if result.returncode:
            raise RuntimeError(name + ' failed')

    def verify():
        if sha(Path(str(stage) + '.sources.json')) != args.source_sha.upper():
            raise ValueError('Source manifest changed')
        manifest = package / 'package-manifest.json'
        if sha(manifest) != args.package_sha.upper():
            raise ValueError('Package manifest changed')
        data = load(manifest)
        if data['sourceSnapshotManifestSha256'].upper() != args.source_sha.upper():
            raise ValueError('Package source mismatch')
        for entry in data['files']:
            if sha(package / entry['path']) != entry['sha256'].upper():
                raise ValueError('Package file changed: ' + entry['path'])
        report['verifiedPackageFiles'] = len(data['files'])

    source_verify = [sys.executable, '-B', ROOT / 'Tests/Rendering/CombinedParity/PrepareProduction.py', 'verify', stage]
    try:
        verify()
        run('source-before', source_verify)
        original = stage / 'Apps/Player/RendererBridge.cs'
        source = original.read_text(encoding='utf-8-sig')
        candidate = candidate_source(source)
        candidate_path = out / 'RendererBridge.candidate.cs'
        candidate_path.write_text(candidate, encoding='utf-8', newline='\n')
        patch = difflib.unified_diff(source.splitlines(keepends=True), candidate.splitlines(keepends=True),
                                     fromfile='a/Apps/Player/RendererBridge.cs', tofile='b/Apps/Player/RendererBridge.cs')
        (out / 'RendererBridge.patch').write_text(''.join(patch), encoding='utf-8', newline='\n')
        report['bridgeSourceSha'] = sha(original)
        report['candidateSha'] = sha(candidate_path)
        program = ROOT / 'Tests/Rendering/FirstLevelRenderTiming/Program.cs'
        for label, bridge in (('baseline', original), ('candidate', candidate_path)):
            directory = out / label
            directory.mkdir()
            project = directory / 'Probe.csproj'
            project.write_text(f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><PlatformTarget>x64</PlatformTarget>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="{xml_path(stage / 'Engine/Managed/Luo.Runtime/Luo.Runtime.csproj')}" />
    <ProjectReference Include="{xml_path(stage / 'Engine/Managed/Luo.Rendering/Luo.Rendering.csproj')}" />
    <Compile Include="{xml_path(program)}" />
    <Compile Include="{xml_path(bridge)}" />
  </ItemGroup>
</Project>
''', encoding='utf-8')
            bin_dir = directory / 'bin'
            run(label + '-build', ['dotnet', 'build', project, '-c', 'Release',
                                 '--artifacts-path', directory / 'obj', '-o', bin_dir])
            for name in LIBRARIES:
                shutil.copy2(package / name, bin_dir / name)
                if sha(bin_dir / name) != sha(package / name):
                    raise ValueError('Copied library changed: ' + name)
            run(label + '-capture', ['dotnet', bin_dir / 'Probe.dll', package / 'Games/LUO/LUO.luoproject',
                                    package / 'LuoNative.dll', package / 'Shaders', directory / 'capture'])
        base_capture, candidate_capture = out / 'baseline/capture', out / 'candidate/capture'
        base_results, candidate_results = load(base_capture / 'results.json'), load(candidate_capture / 'results.json')
        report['measurements'] = [
            {'width': b['width'], 'height': b['height'], 'renderScale': b['renderScale'],
             'baselineBytesPerFrame': b['managedBytesPerFrame'], 'candidateBytesPerFrame': c['managedBytesPerFrame'],
             'baselineSubmitP95Ms': b['submitP95Ms'], 'candidateSubmitP95Ms': c['submitP95Ms']}
            for b, c in zip(base_results['results'], candidate_results['results'], strict=True)
            if (b['width'], b['height'], b['renderScale']) == (c['width'], c['height'], c['renderScale'])
        ]
        if len(report['measurements']) != 4:
            raise ValueError('Timing configurations differ')
        report['images'] = []
        for image in sorted(base_capture.glob('*.png')):
            same = sha(image) == sha(candidate_capture / image.name)
            report['images'].append({'name': image.name, 'identical': same, 'baselineSha': sha(image),
                                     'candidateSha': sha(candidate_capture / image.name)})
        if len(report['images']) != 4 or not all(item['identical'] for item in report['images']):
            raise ValueError('Rendered images differ')
        if not all(m['candidateBytesPerFrame'] < m['baselineBytesPerFrame'] for m in report['measurements']):
            raise ValueError('Allocation reduction not observed in every configuration')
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
