"""Verify sealed F5 captures against a prior sealed release.

Differences are reported by default. Use --require-identical for an unchanged-renderer regression.
"""
import argparse
import hashlib
import json
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[3]
GROUPS = {
    'first-level': ('first-level/capture', '*.rgba', 1),
    'fixed': ('fixed/images', 'Test_*.png', 6),
    'aa': ('aa/rgba', '*.rgba', 6),
    'deferred': ('deferred/rgba', '*.rgba', 19),
}

def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().lower()

def load(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))

def verified_digest(root, path, files):
    key = path.relative_to(root).as_posix()
    expected = files.get(key)
    if expected is None:
        raise ValueError('File is not sealed: ' + key)
    actual = digest(path)
    if actual != expected.lower():
        raise ValueError('Sealed file changed: ' + key)
    return actual

def compare(root, candidate, baseline, require_identical=False):
    candidate_files = load(candidate/'manifest.json')['files']
    baseline_files = load(baseline/'manifest.json')['files']
    run_path = candidate/'run.json'
    verified_digest(root, run_path, candidate_files)
    run = load(run_path)
    if not run['success'] or set(run['checks']) != set(GROUPS) or any(run['checks'].values()):
        raise ValueError('Release checks did not complete successfully')
    results = {}
    for name, (subdir, pattern, count) in GROUPS.items():
        old_dir = baseline/subdir
        new_dir = candidate/subdir
        old_names = {p.name for p in old_dir.glob(pattern)}
        new_names = {p.name for p in new_dir.glob(pattern)}
        if len(old_names) != count or new_names != old_names:
            raise ValueError('Capture set mismatch: ' + name)
        rows = {}
        for filename in sorted(old_names):
            old_sha = verified_digest(root, old_dir/filename, baseline_files)
            new_sha = verified_digest(root, new_dir/filename, candidate_files)
            rows[filename] = {'identical': old_sha == new_sha, 'baselineSha256': old_sha,
                              'candidateSha256': new_sha}
        results[name] = rows
    differences = sum(not row['identical'] for group in results.values() for row in group.values())
    return {'validEvidence': True, 'requireIdentical': require_identical, 'differences': differences,
            'passed': not require_identical or differences == 0, 'groups': results}

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('candidate', type=Path)
    parser.add_argument('baseline', type=Path)
    parser.add_argument('--output', required=True, type=Path)
    parser.add_argument('--require-identical', action='store_true')
    args = parser.parse_args()
    report = None
    try:
        report = compare(ROOT, args.candidate.resolve(), args.baseline.resolve(), args.require_identical)
    except (ValueError, OSError, KeyError, TypeError) as error:
        report = {'validEvidence': False, 'passed': False, 'error': str(error)}
    args.output.parent.mkdir(parents=True, exist_ok=True)
    with args.output.open('x', encoding='utf-8') as output:
        json.dump(report, output, indent=2)
        output.write('\n')
    print(json.dumps({k:v for k,v in report.items() if k != 'groups'}, indent=2))
    return 0 if report['passed'] else 1

if __name__ == '__main__':
    sys.exit(main())

