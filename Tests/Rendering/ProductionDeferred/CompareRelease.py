"""Compare all r19 GPU readbacks with the sealed r17 readbacks."""
import argparse
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
BASE = ROOT / 'Out/ProductionDeferred-R17-20261221-r02'


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('capture', type=Path)
    parser.add_argument('output', type=Path)
    args = parser.parse_args()
    manifest = json.loads((BASE / 'manifest.json').read_text(encoding='utf-8-sig'))['files']
    rows = {}
    for path in sorted(args.capture.glob('*.rgba')):
        old = BASE / 'rgba' / path.name
        key = old.relative_to(ROOT).as_posix()
        if sha(old) != manifest[key].lower():
            raise ValueError('Archived readback changed: ' + path.name)
        a, b = path.read_bytes(), old.read_bytes()
        if len(a) != 480 * 360 * 4 or len(a) != len(b):
            raise ValueError('Invalid readback size: ' + path.name)
        delta = [max(abs(a[i+j]-b[i+j]) for j in range(3)) for i in range(0,len(a),4)]
        rows[path.stem] = dict(same=a == b, maxRgbDifference=max(delta), pixelsOver8=sum(d>8 for d in delta),
                               r19Sha256=sha(path), r17Sha256=sha(old))
    if len(rows) != 19:
        raise ValueError('Expected 19 readbacks')
    args.output.write_text(json.dumps({'scope':'All sealed r17 and r19 RGBA readbacks','results':rows},indent=2)+'\n',encoding='utf-8')
    print('Compared', len(rows), 'readbacks, identical', sum(r['same'] for r in rows.values()))


if __name__ == '__main__':
    main()
