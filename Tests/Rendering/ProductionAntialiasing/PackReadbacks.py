"""Save RGB previews of the production DLL's RGBA8 readbacks and verify them."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / 'Tests/Rendering/Capture'))
from CompareCaptures import read_rgb, write_rgb


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('input', type=Path)
    parser.add_argument('output', type=Path)
    args = parser.parse_args()
    args.output.mkdir(exist_ok=False)
    results = []
    for mode in ('plain', 'fxaa', 'smaa'):
        for shape in ('flat', 'edge'):
            name = f'{mode}-{shape}'
            raw = (args.input / (name + '.rgba')).read_bytes()
            if len(raw) != 640 * 480 * 4:
                raise ValueError(f'{name}: invalid RGBA8 size')
            rgb = bytearray(640 * 480 * 3)
            for channel in range(3):
                rgb[channel::3] = raw[channel::4]
            path = args.output / (name + '.png')
            write_rgb(path, 640, 480, rgb)
            if read_rgb(path, 640, 480) != rgb:
                raise ValueError(f'{name}: PNG RGB round trip failed')
            results.append(dict(name=name, alphaMin=min(raw[3::4]), alphaMax=max(raw[3::4]),
                                pngSha256=hashlib.sha256(path.read_bytes()).hexdigest()))
    print(json.dumps(dict(width=640, height=480, results=results), indent=2))


if __name__ == '__main__':
    main()
