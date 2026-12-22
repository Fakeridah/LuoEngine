"""Compare two fixed-view Unity reports with verified capture provenance."""
import argparse
import hashlib
import json
from pathlib import Path


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def load(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for side in ('left', 'right'):
        parser.add_argument('--' + side + '-report', type=Path, required=True)
        parser.add_argument('--' + side + '-capture', type=Path, required=True)
    parser.add_argument('--output', type=Path, required=True)
    args = parser.parse_args()
    sides = []
    for report_path, capture in ((args.left_report, args.left_capture), (args.right_report, args.right_capture)):
        report = load(report_path)
        diagnostic = load(capture / 'host-diagnostics.json')
        views = {(r['scene'], r['view']): r for r in report['results']}
        scenes = {r['scene']: r for r in diagnostic['scenes']}
        sides.append((views, scenes, load(capture / 'capture.json'), digest(report_path),
                      digest(capture / 'host-diagnostics.json'), capture))
    left, right = sides
    if left[0].keys() != right[0].keys() or left[2]['scenes'] != right[2]['scenes']:
        raise ValueError('Scene sources or reference poses differ')
    rows = []
    for key in sorted(left[0]):
        scene, view = key
        a, b = left[0][key], right[0][key]
        if a['referenceSha256'] != b['referenceSha256']:
            raise ValueError('Unity reference differs: ' + str(key))
        row = dict(scene=scene, view=view, referenceSha256=a['referenceSha256'])
        for label, side, result in (('left', left, a), ('right', right, b)):
            path = side[5] / (scene + '-' + view + '.png')
            if digest(path) != result['candidateSha256']:
                raise ValueError('Candidate hash mismatch: ' + str(path))
            settings = side[1][scene]
            row[label] = dict(candidateSha256=result['candidateSha256'], samples=settings['samples'],
                              postProcess=settings['postProcess'], meanAbsSrgb=result['meanAbsSrgb'],
                              fractionOverThreshold=result['fractionOverThreshold'])
        row['delta'] = {k: b[k] - a[k] for k in ('meanAbsSrgb', 'fractionOverThreshold')}
        rows.append(row)
    result = dict(scope='Offline comparison of fixed views against identical Unity references',
                  reportSha256=[left[3], right[3]], diagnosticsSha256=[left[4], right[4]], results=rows)
    args.output.write_text(json.dumps(result, indent=2) + '\n', encoding='utf-8')
    print('Verified and compared', len(rows), 'fixed views')


if __name__ == '__main__':
    main()
