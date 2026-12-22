"""Localize differences in existing scene captures without running the renderer."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / 'Tests/Rendering/Capture'))
from CompareCaptures import read_rgb, write_rgb

WIDTH, HEIGHT = 960, 540
NAMES = [f'Test_{scene}-{view}.png' for scene in 'ABC' for view in ('spawn', 'detail')]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def analyze(candidate, reference):
    total = over1 = over8 = peak = 0
    bounds = [WIDTH, HEIGHT, -1, -1]
    tiles = [[0 for _ in range(8)] for _ in range(6)]
    for y in range(HEIGHT):
        for x in range(WIDTH):
            i = (y * WIDTH + x) * 3
            delta = [abs(candidate[i + c] - reference[i + c]) for c in range(3)]
            d = max(delta)
            total += sum(delta)
            peak = max(peak, d)
            over1 += d > 1
            if d > 8:
                over8 += 1
                bounds[0] = min(bounds[0], x)
                bounds[1] = min(bounds[1], y)
                bounds[2] = max(bounds[2], x)
                bounds[3] = max(bounds[3], y)
                tiles[y * 6 // HEIGHT][x * 8 // WIDTH] += 1

    # Sample the same interior pixels for each small image translation.
    shifts = []
    for dy in range(-2, 3):
        for dx in range(-2, 3):
            error = count = 0
            for y in range(4, HEIGHT - 4, 8):
                for x in range(4, WIDTH - 4, 8):
                    a = (y * WIDTH + x) * 3
                    b = ((y + dy) * WIDTH + x + dx) * 3
                    error += sum(abs(candidate[a + c] - reference[b + c]) for c in range(3))
                    count += 3
            shifts.append({'dx': dx, 'dy': dy, 'meanChannelError': error / count})
    shifts.sort(key=lambda item: item['meanChannelError'])
    zero = next(item for item in shifts if item['dx'] == item['dy'] == 0)
    return {'meanChannelError': total / (WIDTH * HEIGHT * 3), 'maxChannelError': peak,
            'pixelsOver1': over1, 'pixelsOver8': over8,
            'boundsOver8Inclusive': bounds if over8 else None,
            'tilesOver8Rows6Columns8': tiles, 'bestSampledShift': shifts[0], 'zeroShift': zero}


def compare_changes(a, b):
    """Compare signed release-minus-previous changes at matching pixel coordinates."""
    ar, ap = a
    br, bp = b
    intersection = union = matching = 0
    for i in range(0, len(ar), 3):
        da = tuple(ar[i+c] - ap[i+c] for c in range(3))
        db = tuple(br[i+c] - bp[i+c] for c in range(3))
        changed_a, changed_b = max(map(abs, da)) > 8, max(map(abs, db)) > 8
        union += changed_a or changed_b
        if changed_a and changed_b:
            intersection += 1
            matching += max(abs(da[c] - db[c]) for c in range(3)) <= 1
    return {'pixelsInEither': union, 'pixelsInBoth': intersection,
            'matchingSignedChangesWithin1': matching}


def write_difference(path, a, b):
    pixels = bytearray(WIDTH * HEIGHT * 3)
    for i in range(0, len(a), 3):
        d = max(abs(a[i+c] - b[i+c]) for c in range(3))
        pixels[i] = min(255, d * 4) if d > 8 else 0
    write_rgb(path, WIDTH, HEIGHT, pixels)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('output', type=Path)
    p.add_argument('--release-images', required=True, type=Path)
    p.add_argument('--previous-images', required=True, type=Path)
    p.add_argument('--reference-images', required=True, type=Path)
    p.add_argument('--release-manifest', required=True, type=Path)
    p.add_argument('--release-manifest-sha', required=True)
    p.add_argument('--previous-manifest', required=True, type=Path)
    p.add_argument('--previous-manifest-sha', required=True)
    args = p.parse_args()
    if sha(args.release_manifest) != args.release_manifest_sha.upper() or sha(args.previous_manifest) != args.previous_manifest_sha.upper():
        raise ValueError('Input manifest hash mismatch')
    release_files = json.loads(args.release_manifest.read_text(encoding='utf-8-sig'))['files']
    previous_manifest = json.loads(args.previous_manifest.read_text(encoding='utf-8-sig'))
    previous_results = {item['name']: item for item in previous_manifest['results']}
    for name in NAMES:
        release_key = (args.release_images / name).resolve().relative_to(ROOT).as_posix()
        if sha(args.release_images / name) != release_files[release_key].upper():
            raise ValueError('Release image changed: ' + name)
        if sha(args.previous_images / name) != previous_manifest['files']['images/' + name].upper():
            raise ValueError('Previous image changed: ' + name)
        if sha(args.reference_images / name) != previous_results[name]['referenceSha256'].upper():
            raise ValueError('Reference image changed: ' + name)
    args.output.mkdir(parents=True, exist_ok=False)
    results, changes = [], {}
    for name in NAMES:
        paths = [directory / name for directory in
                 (args.release_images, args.previous_images, args.reference_images)]
        release, previous, reference = [read_rgb(path, WIDTH, HEIGHT) for path in paths]
        if name.startswith(('Test_B-', 'Test_C-')):
            changes[name] = (release, previous)
            write_difference(args.output / ('difference-' + name), release, previous)
        results.append({'name': name, 'sha256': dict(zip(('release', 'previous', 'reference'), map(sha, paths))),
                        'releaseVsPrevious': analyze(release, previous),
                        'previousVsReference': analyze(previous, reference)})
    report = {'scope': 'Offline localization of existing captures, no new GPU rendering',
              'width': WIDTH, 'height': HEIGHT, 'results': results,
              'sharedChanges': {view: compare_changes(changes['Test_B-' + view + '.png'],
                                                    changes['Test_C-' + view + '.png'])
                                for view in ('spawn', 'detail')}}
    (args.output / 'results.json').write_text(json.dumps(report, indent=2) + '\n', encoding='utf-8')
    for item in results:
        a = item['releaseVsPrevious']
        print(item['name'], 'mean=', round(a['meanChannelError'], 5), 'max=', a['maxChannelError'],
              'over8=', a['pixelsOver8'], 'bounds=', a['boundsOver8Inclusive'],
              'bestShift=', a['bestSampledShift'])


if __name__ == '__main__':
    main()
