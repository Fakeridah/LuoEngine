"""Record the first-level graphics defaults in Unity and a frozen Luo snapshot.

This is a serialized source audit. It does not execute Unity or the renderer.
"""
import argparse
import hashlib
import json
import re
from pathlib import Path


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read(path):
    return path.read_text(encoding='utf-8-sig').replace('\r\n', '\n')


def field(text, name):
    match = re.search(r'(?m)^\s*' + re.escape(name) + r':\s*([^\n]*)', text)
    if not match:
        raise ValueError('Missing field: ' + name)
    return match.group(1).strip()


def lines(text, pattern):
    return [{'line': i, 'text': line.strip()} for i, line in enumerate(text.splitlines(), 1)
            if re.search(pattern, line)]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ('unity', 'stage', 'manifest', 'output'):
        parser.add_argument('--' + name, type=Path, required=True)
    parser.add_argument('--manifest-sha', required=True)
    args = parser.parse_args()
    if sha(args.manifest) != args.manifest_sha.lower():
        raise ValueError('Frozen source manifest changed')
    manifest = json.loads(read(args.manifest))['files']
    base = 'Assets/Ridah/RidahRendering/SceneRenderSettings/'
    originals = ['ProjectSettings/GraphicsSettings.asset', 'ProjectSettings/QualitySettings.asset',
                 base + 'High Universal Render Pipeline Asset.asset',
                 base + 'High Universal Render Pipeline Asset.asset.meta',
                 base + 'High Universal Render Deferred.asset',
                 base + 'High Universal Render Deferred.asset.meta', 'Assets/_Recovery/0.unity',
                 'Assets/Ridah/GameFramework/LuoProgressAndSettings.cs']
    selected = ['Games/LUO/Model.cs', 'Games/LUO/Gameplay/MsaaPolicy.cs',
                'Games/LUO/Gameplay/SceneGraphicsSettings.cs', 'Games/LUO/Gameplay/SceneLighting.cs',
                'Games/LUO/Gameplay/UnityTestEnvironment.cs', 'Games/LUO/LuoGameModule.cs',
                'Games/LUO/Levels/FirstLevel.json', 'Engine/Managed/Luo.Engine/RenderContracts.cs']
    source_hashes = {}
    for name in selected:
        digest = sha(args.stage / name)
        if manifest.get(name) != digest:
            raise ValueError('Snapshot source mismatch: ' + name)
        source_hashes[name] = digest
    pipeline = read(args.unity / originals[2])
    renderer = read(args.unity / originals[4])
    scene = read(args.unity / 'Assets/_Recovery/0.unity')
    render_settings = re.search(r'(?ms)^--- !u!104 &[^\n]*\nRenderSettings:.*?(?=^--- |\Z)', scene)
    if not render_settings:
        raise ValueError('Scene RenderSettings missing')
    blocks = re.split(r'(?m)^--- !u!114 &(-?\d+)[^\n]*\n', renderer)
    ssao = [(blocks[i-1], blocks[i]) for i in range(2, len(blocks), 2)
            if re.search(r'(?m)^  m_Name: ScreenSpaceAmbientOcclusion\s*$', blocks[i])]
    if len(ssao) != 1:
        raise ValueError('Expected one SSAO feature')
    feature_id, feature = ssao[0]
    features = re.search(r'(?ms)^  m_RendererFeatures:\n(.*?)(?=^  [^\s-])', renderer)
    if not features or not re.search(r'fileID: ' + re.escape(feature_id) + r'}', features.group(1)):
        raise ValueError('SSAO feature is not listed by the renderer')
    unity_settings = read(args.unity / originals[-1])
    model = read(args.stage / 'Games/LUO/Model.cs')
    policy = read(args.stage / 'Games/LUO/Gameplay/MsaaPolicy.cs')
    graphics = read(args.stage / 'Games/LUO/Gameplay/SceneGraphicsSettings.cs')
    report = {
        'scope': 'Serialized source audit; no runtime settings or camera override verification',
        'sourceManifestSha256': args.manifest_sha.lower(),
        'unitySourceHashes': {n: sha(args.unity / n) for n in originals},
        'snapshotSourceHashes': source_hashes,
        'unity': {'currentQuality': field(read(args.unity / originals[1]), 'm_CurrentQuality'),
                  'pipelineMsaa': field(pipeline, 'm_MSAA'),
                  'defaultRendererIndex': field(pipeline, 'm_DefaultRendererIndex'),
                  'mainShadowResolution': field(pipeline, 'm_MainLightShadowmapResolution'),
                  'rendererMode': field(renderer, 'm_RenderingMode'),
                  'ssaoActive': field(feature, 'm_Active'),
                  'sceneSkybox': field(render_settings.group(), 'm_SkyboxMaterial'),
                  'sceneAmbientMode': field(render_settings.group(), 'm_AmbientMode'),
                  'sceneReflectionIntensity': field(render_settings.group(), 'm_ReflectionIntensity'),
                  'msaaDefaultSource': lines(unity_settings, r'antiAliasing = GetCurrentMsaaSamples|GetOriginalMsaaSamples\(\)|return samples <= 1 \? 0 : samples|return originals.TryGetValue\(pipeline')},
        'snapshot': {'msaaAndAaDefaults': lines(model, r'public int MsaaSamples|public SceneAntialiasingMode\? AntialiasingMode'),
                     'msaaPolicy': lines(policy, r'Normalize\(|return normalized == 0'),
                     'graphicsPolicy': lines(graphics, r'defaults.Antialiasing|settings.AntialiasingMode|plan.AmbientOcclusion =')},
    }
    args.output.write_text(json.dumps(report, indent=2) + '\n', encoding='utf-8')
    print('Graphics defaults source audit written.')


if __name__ == '__main__':
    main()
