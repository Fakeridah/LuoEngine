"""Locate first-level differences in archived images without loading scene assets."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / 'Tests/Rendering/Capture'))
from CompareCaptures import read_rgb, write_rgb

W, H = 640, 360
RELEASE = ROOT / 'Out/RenderingReleaseR24-20261221-r01'
REFERENCE = ROOT / 'Out/FirstLevelReference-20261220-r05'
SURFACE = ROOT / 'Out/FirstLevelStaticSurface-20261220-r05'
UNIFORM = ROOT / 'Out/FirstLevelUniform-20261220-r02'
POSE_KEYS = ('position', 'rotation', 'verticalFov', 'near', 'far', 'width', 'height')


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().lower()


def load(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def checked(directory, name):
    expected = load(directory / 'batch.json')['artifacts'][name].lower()
    path = directory / name
    if sha(path) != expected:
        raise ValueError('Archived input changed: ' + str(path))
    return path


def differences(a, b):
    return [max(abs(a[i+c] - b[i+c]) for c in range(3)) for i in range(0, len(a), 3)]


def regions(current, historical, uniform):
    # Group significant pixels within two pixels in either direction.
    remaining = {i for i, d in enumerate(current) if d > 8}
    found = []
    while remaining:
        seed = remaining.pop()
        pending, points = [seed], []
        while pending:
            i = pending.pop()
            points.append(i)
            x, y = i % W, i // W
            for ny in range(max(0, y-2), min(H, y+3)):
                for nx in range(max(0, x-2), min(W, x+3)):
                    n = ny*W + nx
                    if n in remaining:
                        remaining.remove(n)
                        pending.append(n)
        xs, ys = [i % W for i in points], [i // W for i in points]
        found.append({'pixels': len(points), 'boundsInclusive': [min(xs), min(ys), max(xs), max(ys)],
                      'peak': max(current[i] for i in points), 'over32': sum(current[i] > 32 for i in points),
                      'sharedWithHistoricalOver8': sum(historical[i] > 8 for i in points),
                      'sharedWithUniformOver8': sum(uniform[i] > 8 for i in points)})
    return sorted(found, key=lambda r: (-r['pixels'], r['boundsInclusive']))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output', type=Path)
    args = parser.parse_args()
    manifest = RELEASE / 'manifest.json'
    if sha(manifest).upper() != '0CF88D589BD105315E01CD7240FB023ABD3DAA677CE9E7F937629AB2116F87CF':
        raise ValueError('Release manifest changed')
    current = RELEASE / 'first-level/capture/first-level.png'
    key = current.relative_to(ROOT).as_posix()
    if sha(current) != load(manifest)['files'][key].lower():
        raise ValueError('Release image changed')
    ref = checked(REFERENCE, 'unity.png')
    old = checked(SURFACE, 'native-converted.png')
    un = checked(UNIFORM, 'native-uniform.png')
    uu = checked(UNIFORM, 'unity-uniform.png')
    poses = [load(checked(d, 'pose.json')) for d in (REFERENCE, SURFACE, UNIFORM)]
    if any(any(p[k] != poses[0][k] for k in POSE_KEYS) for p in poses[1:]):
        raise ValueError('Archived camera poses differ')
    a, b, c, d, e = [read_rgb(p, W, H) for p in (current, ref, old, un, uu)]
    now, past, uniform = differences(a, b), differences(c, b), differences(d, e)
    if sum(v > 8 for v in now) != 15758 or sum(v > 8 for v in uniform) != 671:
        raise ValueError('Archived residual counts changed')
    components = regions(now, past, uniform)
    report = {'scope': 'Offline screen-space differences; no object or texture identification',
              'width': W, 'height': H, 'sha256': {str(p.relative_to(ROOT)).replace('\\', '/'): sha(p)
                                                 for p in (current, ref, old, un, uu)},
              'threshold': 8, 'regionDistancePixels': 2,
              'currentOver8': sum(v > 8 for v in now), 'historicalOver8': sum(v > 8 for v in past),
              'uniformOver8': sum(v > 8 for v in uniform),
              'currentSharedHistoricalOver8': sum(x > 8 and y > 8 for x, y in zip(now, past)),
              'currentSharedUniformOver8': sum(x > 8 and y > 8 for x, y in zip(now, uniform)),
              'regionCount': len(components), 'largestRegions': components[:20],
              'regions': components}
    args.output.mkdir(parents=True, exist_ok=False)
    (args.output / 'results.json').write_text(json.dumps(report, indent=2) + '\n', encoding='utf-8')
    mask = bytearray(W*H*3)
    for i, (x, y, z) in enumerate(zip(now, past, uniform)):
        mask[3*i:3*i+3] = bytes((255 if x > 8 else 0, 255 if z > 8 else 0, 255 if y > 8 else 0))
    write_rgb(args.output / 'overlap-mask.png', W, H, mask)
    print(json.dumps({k: v for k, v in report.items() if k not in ('regions', 'sha256')}, indent=2))


if __name__ == '__main__':
    main()
