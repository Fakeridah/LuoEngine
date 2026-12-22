"""Compare first-level production and instrumented readbacks."""
import argparse
import hashlib
import json
from pathlib import Path


def digest(data):
    return hashlib.sha256(data).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('production', type=Path)
    parser.add_argument('inspect', type=Path)
    parser.add_argument('output', type=Path)
    args = parser.parse_args()
    a = (args.production / 'first-level.rgba').read_bytes()
    b = (args.inspect / 'first-level.rgba').read_bytes()
    if len(a) != 640 * 360 * 4 or len(b) != len(a):
        raise ValueError('Unexpected RGBA8 dimensions')
    differences = [abs(a[i+c] - b[i+c]) for i in range(0,len(a),4) for c in range(3)]
    mae, maximum = sum(differences)/len(differences), max(differences)
    reports = [json.loads((p / 'results.json').read_text(encoding='utf-8-sig'))
               for p in (args.production, args.inspect)]
    passed = all(r['passed'] for r in reports) and mae <= .05 and maximum <= 4
    result = dict(passed=passed, mae=mae, maxChannelDifference=maximum,
                  pixelsOver8=sum(max(differences[i:i+3]) > 8 for i in range(0,len(differences),3)),
                  productionSha256=digest(a), instrumentedSha256=digest(b))
    args.output.write_text(json.dumps(result, indent=2) + '\n', encoding='utf-8')
    print(json.dumps(result))
    return 0 if passed else 1


if __name__ == '__main__':
    raise SystemExit(main())
