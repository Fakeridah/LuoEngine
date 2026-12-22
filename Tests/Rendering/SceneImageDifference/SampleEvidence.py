"""Trace the legacy scene difference through the archived sample-count experiment."""
import argparse
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
RELEASE = ROOT / 'Out/RenderingReleaseR24-20261221-r01'
CONTROLLED = ROOT / 'Out/DeferredR18ControlledSamples-20261221-r01'
PREVIOUS = ROOT / 'Tests/Rendering/DeferredSceneHost/Evidence-2026-12-20-r01'
DEFAULT = ROOT / 'Out/DeferredR18Scene-20261221-r01/images'
PINS = {RELEASE: '0CF88D589BD105315E01CD7240FB023ABD3DAA677CE9E7F937629AB2116F87CF',
        CONTROLLED: '81D63D165931201DDEFAAE813A64C10F565543F8F1B771FCCF22136D46CF126E',
        PREVIOUS: '10DFA22873DAB76A054FB9733ED2C1E3FFB35B3B968F52BF138679258C9D3061'}


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def load(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output', type=Path)
    args = parser.parse_args()
    manifests = {}
    for directory, pin in PINS.items():
        if sha(directory / 'manifest.json') != pin:
            raise ValueError('Manifest changed: ' + str(directory))
        manifests[directory] = load(directory / 'manifest.json')['files']

    def verified(directory, name, key):
        path = directory / name
        if sha(path) != manifests[directory][key].upper():
            raise ValueError('Evidence changed: ' + str(path))
        return path

    r24key = lambda path: path.relative_to(ROOT).as_posix()
    release_diag = RELEASE / 'fixed/images/host-diagnostics.json'
    control_diag = CONTROLLED / 'images/host-diagnostics.json'
    previous_diag = PREVIOUS / 'host-diagnostics.json'
    for d, p, k in ((RELEASE, release_diag, r24key(release_diag)),
                    (CONTROLLED, control_diag, r24key(control_diag)),
                    (PREVIOUS, previous_diag, 'host-diagnostics.json')):
        verified(d, p.relative_to(d), k)
    rd, cd, pd = (load(p)['scenes'] for p in (release_diag, control_diag, previous_diag))
    settings = [{'scene': r['scene'], 'r24Samples': r['samples'],
                 'r18ControlledSamples': c['samples'], 'r18OriginalSamples': c['originalSamples'],
                 'previousSamples': p['samples']} for r, c, p in zip(rd, cd, pd)]
    images = []
    for scene in 'ABC':
        for view in ('spawn', 'detail'):
            name = f'Test_{scene}-{view}.png'
            release = RELEASE / 'fixed/images' / name
            control = CONTROLLED / 'images' / name
            previous = PREVIOUS / 'images' / name
            verified(RELEASE, release.relative_to(RELEASE), r24key(release))
            verified(CONTROLLED, control.relative_to(CONTROLLED), r24key(control))
            verified(PREVIOUS, previous.relative_to(PREVIOUS), 'images/' + name)
            images.append({'name': name, 'r24MatchesR18Default': sha(release) == sha(DEFAULT / name),
                           'r18ControlledMatchesPrevious': sha(control) == sha(previous),
                           'r24MatchesPrevious': sha(release) == sha(previous)})
    report = {'scope': 'Offline comparison of archived image hashes and sample metadata',
              'settings': settings, 'images': images}
    with args.output.open('x', encoding='utf-8') as f:
        json.dump(report, f, indent=2)
        f.write('\n')
    print(json.dumps(report, indent=2))


if __name__ == '__main__':
    main()
