"""Compare archived Deferred evidence inputs with a published source snapshot.

This checks source provenance only. It does not execute rendering tests.
"""
import argparse
import hashlib
import json
from pathlib import Path


ROOT = Path(__file__).resolve().parents[3]
HOST = ROOT / 'Tests/Rendering/DeferredHost/Evidence-2026-12-20-r02'
SCENE = ROOT / 'Tests/Rendering/DeferredSceneHost/Evidence-2026-12-20-r01'


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def load(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def rendering_input(name):
    return (name.startswith(('Engine/Native/src/renderer', 'Engine/Shaders/',
                             'Engine/Managed/Luo.Rendering/'))
            or name in ('Engine/Native/include/luo_api.h',
                        'Engine/Managed/Luo.Engine/RenderContracts.cs',
                        'Apps/Player/RendererBridge.cs'))


def snapshot_inputs(snapshot):
    candidates = [snapshot / 'Engine/Native/src/renderer.cpp',
                  snapshot / 'Engine/Native/include/luo_api.h',
                  snapshot / 'Engine/Managed/Luo.Engine/RenderContracts.cs',
                  snapshot / 'Apps/Player/RendererBridge.cs']
    candidates.extend((snapshot / 'Engine/Native/src').glob('renderer*'))
    for folder in ('Engine/Shaders', 'Engine/Managed/Luo.Rendering'):
        candidates.extend((snapshot / folder).rglob('*'))
    return {p.relative_to(snapshot).as_posix() for p in candidates if p.is_file()
            and not {'bin', 'obj'}.intersection(p.relative_to(snapshot).parts)
            and p.suffix.lower() in ('.cpp', '.h', '.inc', '.hlsl', '.hlsli', '.cs')}


def evidence_inputs(directory, input_key, source_name):
    manifest = load(directory / 'manifest.json')
    expected = manifest['files'][source_name]
    if digest(directory / source_name) != expected:
        raise ValueError(f'Evidence source manifest hash mismatch: {source_name}')
    inputs = manifest[input_key]
    source_files = load(directory / source_name)['files']
    for name, value in inputs.items():
        if source_files.get(name) != value:
            raise ValueError(f'Evidence input disagrees with source manifest: {name}')
    return {name: value for name, value in inputs.items() if rendering_input(name)}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--snapshot', required=True, type=Path)
    parser.add_argument('--output', required=True, type=Path)
    args = parser.parse_args()
    evidence = {
        'DeferredHost-r02': evidence_inputs(HOST, 'candidateInputs', 'candidate-source-manifest.json'),
        'DeferredSceneHost-r01': evidence_inputs(SCENE, 'currentInputs', 'source-manifest.json'),
    }
    rows = {}
    for label, inputs in evidence.items():
        rows[label] = []
        for name, expected in sorted(inputs.items()):
            path = args.snapshot / name
            actual = digest(path) if path.is_file() else None
            status = 'missing' if actual is None else 'match' if actual == expected else 'changed'
            rows[label].append(dict(path=name, evidence=expected, snapshot=actual, status=status))
    snapshot_names = snapshot_inputs(args.snapshot)
    uncovered = {label: sorted(snapshot_names - set(inputs)) for label, inputs in evidence.items()}
    result = {
        'scope': 'Source provenance only, no GPU or image validation',
        'snapshot': str(args.snapshot.resolve()),
        'evidenceManifestHashes': {
            'DeferredHost-r02': digest(HOST / 'manifest.json'),
            'DeferredSceneHost-r01': digest(SCENE / 'manifest.json'),
        },
        'counts': {label: {status: sum(row['status'] == status for row in group)
                           for status in ('match', 'changed', 'missing')}
                   for label, group in rows.items()},
        'snapshotInputsOutsideEvidence': uncovered,
        'inputs': rows,
    }
    args.output.write_text(json.dumps(result, indent=2, ensure_ascii=False) + '\n', encoding='utf-8')
    print(json.dumps(result['counts'], sort_keys=True))


if __name__ == '__main__':
    main()
