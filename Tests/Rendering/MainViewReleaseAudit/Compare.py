"""Compare published main views with fixed-view captures and Unity references."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'Capture'))
from CompareCaptures import read_rgb


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def load(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def metrics(a, b):
    if len(a) != len(b) or len(a) != 960 * 540 * 3:
        raise ValueError('Unexpected RGB dimensions')
    diff = bytes(abs(x-y) for x, y in zip(a, b))
    peaks = [max(diff[i:i+3]) for i in range(0, len(diff), 3)]
    return {'meanAbsSrgb': sum(diff) / (len(diff) * 255),
            'pixelsOver8': sum(x > 8 for x in peaks), 'maxChannelDifference': max(peaks)}


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for name in ('capture', 'fixed', 'unity', 'reference', 'native', 'output'):
        p.add_argument('--' + name, type=Path, required=True)
    args = p.parse_args()
    capture = load(args.capture / 'capture.json')
    if capture['nativeSha256'] != sha(args.native) or capture['referenceSha256'] != sha(args.reference):
        raise ValueError('Capture provenance mismatch')
    expected = [scene + '-' + view + '.png' for scene in ('Test_A','Test_B','Test_C')
                for view in ('spawn','detail')]
    if [row['file'] for row in capture['captures']] != expected:
        raise ValueError('Unexpected capture set')
    old = {r['scene'] + '-' + r['view'] + '.png': r
           for r in load(args.fixed / 'comparison/comparison.json')['results']}
    rows = []
    for row in capture['captures']:
        name = row['file']
        main_path, fixed_path, unity_path = args.capture / name, args.fixed / 'images' / name, args.unity / name
        if (sha(main_path) != row['sha256'] or sha(fixed_path) != old[name]['candidateSha256']
                or sha(unity_path) != old[name]['referenceSha256']):
            raise ValueError('Image hash mismatch: ' + name)
        a, b, c = (read_rgb(path, 960, 540) for path in (main_path, fixed_path, unity_path))
        rows.append({'view': name, 'mainVsFixed': metrics(a,b), 'mainVsUnity': metrics(a,c),
                     'fixedVsUnity': metrics(b,c), 'mainSha256': sha(main_path),
                     'fixedSha256': sha(fixed_path), 'unitySha256': sha(unity_path)})
    report = {'scope': 'Published main view compared with same-source offscreen and Unity edit-mode references',
              'nativeSha256': sha(args.native), 'referenceSha256': sha(args.reference), 'views': rows}
    with args.output.open('x', encoding='utf-8') as output:
        json.dump(report, output, indent=2)
        output.write('\n')
    print('Compared', len(rows), 'views')


if __name__ == '__main__':
    main()
