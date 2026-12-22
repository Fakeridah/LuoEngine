"""Compare recorded rendering inputs in two production source manifests."""
import argparse
import hashlib
import json
from pathlib import Path


def read_manifest(path, expected):
    raw = path.read_bytes()
    actual = hashlib.sha256(raw).hexdigest()
    if actual != expected.lower():
        raise ValueError(f'Manifest hash mismatch: {path}')
    data = json.loads(raw.decode('utf-8-sig'))
    files = dict(data['files'])
    for name, value in data.get('tools', {}).items():
        if name in files and files[name] != value:
            raise ValueError(f'Conflicting manifest entries: {name}')
        files[name] = value
    return files


def native(name):
    return (name.startswith(('Engine/Native/src/renderer', 'Engine/Shaders/',
                             'Engine/ThirdParty/SMAA/', 'Engine/Native/src/third_party/TinyEXR/'))
            or name in ('Engine/Native/include/luo_api.h', 'Engine/Native/include/luo_particles.h',
                        'Engine/Native/src/luo_error.h', 'Engine/Native/src/exr_texture.h',
                        'Tests/Rendering/CMakeLists.txt', 'Tests/Rendering/RenderingTests.cpp',
                        'Tests/Rendering/DeferredParity.cpp', 'Tests/Rendering/CaptureNative.cpp'))


def managed(name):
    return (name.startswith(('Engine/Managed/Luo.Rendering/', 'Engine/Managed/Luo.Engine/',
                             'Engine/Managed/Luo.Runtime/', 'Tests/Rendering/HostCapture/'))
            or name == 'Apps/Player/RendererBridge.cs')


def compare(left, right, predicate, include_names=True):
    names = sorted(name for name in left.keys() | right.keys() if predicate(name))
    changed = [name for name in names if left.get(name) != right.get(name)]
    result = {'inputs': len(names), 'matching': len(names) - len(changed), 'changedCount': len(changed)}
    if include_names:
        result['changed'] = changed
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for side in ('left', 'right'):
        parser.add_argument('--' + side, required=True, type=Path)
        parser.add_argument('--' + side + '-sha', required=True)
    parser.add_argument('--output', required=True, type=Path)
    args = parser.parse_args()
    left = read_manifest(args.left, args.left_sha)
    right = read_manifest(args.right, args.right_sha)
    result = {
        'scope': 'Recorded source inputs only, no runtime or image verification',
        'leftSha256': args.left_sha.lower(), 'rightSha256': args.right_sha.lower(),
        'nativeRendering': compare(left, right, native),
        'managedRenderingAndHost': compare(left, right, managed),
        'fixedSceneData': compare(left, right, lambda n: n in
            {f'Games/LUO/Levels/Test_{scene}.json' for scene in 'ABC'}),
        'gameCode': compare(left, right, lambda n: n.startswith('Games/LUO/') and n.endswith('.cs'), False),
    }
    args.output.write_text(json.dumps(result, indent=2) + '\n', encoding='utf-8')
    print(json.dumps({key: {k: v for k, v in result[key].items() if k != 'changed'}
                      for key in ('nativeRendering', 'managedRenderingAndHost', 'fixedSceneData', 'gameCode')}))


if __name__ == '__main__':
    main()
