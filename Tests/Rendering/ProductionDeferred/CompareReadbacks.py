"""Compare production DLL readbacks with the archived pre-Deferred reference."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / 'Tests/Rendering/Capture'))
from CompareCaptures import read_rgb, write_rgb

EVIDENCE = ROOT / 'Tests/Rendering/DeferredHost/Evidence-2026-12-20-r02'
CASES = ('ao', 'clipped', 'cutout', 'environment', 'lightmap', 'lit', 'msaa',
         'orthographic', 'probe', 'skin', 'temporal', 'transparent', 'unlit')
WIDTH, HEIGHT = 480, 360


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('capture', type=Path)
    parser.add_argument('output', type=Path)
    args = parser.parse_args()
    args.output.mkdir(exist_ok=False)
    manifest = json.loads((EVIDENCE / 'manifest.json').read_text(encoding='utf-8-sig'))
    results, failed = {}, False
    for name in CASES:
        path = args.capture / (name + '.rgba')
        if name == 'msaa' and not path.exists():
            results[name] = {'skipped': '4x MSAA unavailable'}
            continue
        ref = EVIDENCE / 'reference' / (name + '.png')
        if digest(ref) != manifest['files']['reference/' + name + '.png']:
            raise ValueError('Reference hash mismatch: ' + name)
        raw = path.read_bytes()
        if len(raw) != WIDTH * HEIGHT * 4:
            raise ValueError('Invalid RGBA8 size: ' + name)
        rgb = bytearray(WIDTH * HEIGHT * 3)
        for channel in range(3):
            rgb[channel::3] = raw[channel::4]
        reference = read_rgb(ref, WIDTH, HEIGHT)
        diff = [abs(a-b) for a, b in zip(rgb, reference)]
        over = sum(max(diff[i:i+3]) > 8 for i in range(0, len(diff), 3))
        mae, maximum = sum(diff)/len(diff), max(diff)
        passed = mae <= .05 and maximum <= 4 and over == 0
        results[name] = dict(mae=mae, max=maximum, pixelsOver8=over, passed=passed,
                             rawSha256=digest(path), referenceSha256=digest(ref))
        failed |= not passed
    for path in sorted(args.capture.glob('*.rgba')):
        raw = path.read_bytes()
        if len(raw) != WIDTH * HEIGHT * 4:
            raise ValueError('Invalid RGBA8 size: ' + path.name)
        rgb = bytearray(WIDTH * HEIGHT * 3)
        for channel in range(3):
            rgb[channel::3] = raw[channel::4]
        png = args.output / (path.stem + '.png')
        write_rgb(png, WIDTH, HEIGHT, rgb)
        if read_rgb(png, WIDTH, HEIGHT) != rgb:
            raise ValueError('PNG round trip failed: ' + path.name)
    report = dict(scope='Production DLL versus archived pre-Deferred reference',
                  referenceManifestSha256=digest(EVIDENCE / 'manifest.json'), results=results)
    (args.output / 'comparison.json').write_text(json.dumps(report, indent=2) + '\n', encoding='utf-8')
    print(json.dumps({name: {k: v for k, v in row.items() if not k.endswith('Sha256')}
                      for name, row in results.items()}, indent=2))
    return int(failed)


if __name__ == '__main__':
    sys.exit(main())
