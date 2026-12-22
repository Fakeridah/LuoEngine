"""Check the local links and release evidence referenced by a demo guide."""

import argparse
import hashlib
import json
from pathlib import Path
import re
import sys
from urllib.parse import unquote, urlsplit


def sha256(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def audit(guide, root):
    errors = []
    text = guide.read_text(encoding='utf-8-sig')
    links = re.findall(r'\[[^\]]+\]\(([^)]+)\)', text)
    local = []
    for link in links:
        parts = urlsplit(link)
        if parts.scheme or parts.netloc or not parts.path:
            continue
        path = (guide.parent / unquote(parts.path)).resolve()
        local.append(path)
        if not path.exists():
            errors.append('Missing link: ' + link)

    def one(description, predicate):
        matches = [path for path in local if predicate(path)]
        if len(matches) != 1:
            errors.append(f'Expected one {description} link, found {len(matches)}')
            return None
        return matches[0] if matches[0].exists() else None

    modern = [p for p in local if p.name == 'result.json' and
              re.fullmatch(r'PreviewR\d+Publish-[\d-]+', p.parent.name)]
    if modern:
        player = one('launcher', lambda p: p.name == 'LuoPlayer.exe')
        publication = one('publication', lambda p: p in modern)
        hashes = re.search(r'源码清单 SHA-256 为 `([0-9A-Fa-f]{64})`，包清单 SHA-256 为 `([0-9A-Fa-f]{64})`', text)
        if not hashes:
            errors.append('Manifest hashes missing from guide')
        try:
            if player and publication and hashes:
                source_hash, package_hash = (value.upper() for value in hashes.groups())
                report = json.loads(publication.read_text(encoding='utf-8-sig'))
                stage_name = Path(report['sourceStage']).name
                if not re.fullmatch(r'PublishSource-[0-9a-f]+-stage', stage_name):
                    raise ValueError('Invalid source snapshot name')
                source = root / 'Out' / (stage_name + '.sources.json')
                package = player.parent / 'package-manifest.json'
                manifest = json.loads(package.read_text(encoding='utf-8-sig'))
                if (report.get('status') != 'passed' or
                    report.get('sourceManifestSha256', '').upper() != source_hash or
                    report.get('packageManifestSha256', '').upper() != package_hash or
                    sha256(source) != source_hash or sha256(package) != package_hash or
                    manifest.get('sourceSnapshotManifestSha256', '').upper() != source_hash or
                    manifest.get('publishScriptSha256', '').upper() != report.get('scriptSha256', '').upper() or
                    not {'publish', 'source-verify'}.issubset(
                        {s.get('name') for s in report.get('steps', []) if s.get('exitCode') == 0})):
                    errors.append('Publication evidence or manifest hashes do not match guide')
        except (OSError, ValueError, KeyError, TypeError, AttributeError) as exc:
            errors.append('Invalid publication evidence: ' + str(exc))
        return {'status': 'failed' if errors else 'passed', 'links': len(links), 'errors': errors}

    player = one('launcher', lambda p: p.name == 'LuoPlayer.exe')
    source_log = one('source verification', lambda p: p.name == 'source-verify.log' and
                     re.fullmatch(r'PublishEvidence-[0-9a-f]+', p.parent.name))
    acceptance = one('acceptance', lambda p: p.name == 'batch.json' and
                     re.fullmatch(r'PreviewR\d+Acceptance-[\d-]+', p.parent.name))
    delta = one('source delta', lambda p: p.name == 'source-delta.json')
    hashes = re.search(r'源码清单 SHA-256 为 `([0-9A-Fa-f]{64})`，包清单 SHA-256 为 `([0-9A-Fa-f]{64})`', text)
    if not hashes:
        errors.append('Manifest hashes missing from guide')
    try:
        if hashes and source_log and player and acceptance:
            source_hash, package_hash = (value.upper() for value in hashes.groups())
            source_id = source_log.parent.name.removeprefix('PublishEvidence-')
            source = root / 'Out' / f'PublishSource-{source_id}-stage.sources.json'
            package = player.parent / 'package-manifest.json'
            for path, expected in ((source, source_hash), (package, package_hash)):
                if not path.is_file() or sha256(path) != expected:
                    errors.append('Manifest hash mismatch or missing: ' + str(path))
            report = json.loads(acceptance.read_text(encoding='utf-8-sig'))
            if (report.get('status') != 'passed' or
                report.get('sourceManifestSha256', '').upper() != source_hash or
                report.get('packageManifestSha256', '').upper() != package_hash):
                errors.append('Acceptance status or manifest hashes do not match guide')
        if delta:
            report = json.loads(delta.read_text(encoding='utf-8-sig'))
            if report.get('status') != 'passed':
                errors.append('Source delta did not pass')
    except (OSError, ValueError, TypeError, AttributeError) as exc:
        errors.append('Invalid release evidence: ' + str(exc))
    return {'status': 'failed' if errors else 'passed', 'links': len(links), 'errors': errors}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('guide', type=Path)
    parser.add_argument('--root', type=Path, default=Path(__file__).resolve().parents[1])
    args = parser.parse_args()
    try:
        result = audit(args.guide.resolve(), args.root.resolve())
    except OSError as exc:
        result = {'status': 'failed', 'errors': [str(exc)]}
    print(json.dumps(result, ensure_ascii=False, indent=2))
    return 0 if result['status'] == 'passed' else 1


if __name__ == '__main__':
    sys.exit(main())
