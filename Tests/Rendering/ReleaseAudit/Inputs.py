"""Resolve the frozen release inputs shared by the GPU test runners."""
import argparse
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / 'Tests/Rendering/FirstLevelReleaseAudit'))
import Run as release


def parse_inputs(description):
    parser = argparse.ArgumentParser(description=description)
    parser.add_argument('output', type=Path)
    parser.add_argument('--stage', type=Path)
    parser.add_argument('--package', type=Path)
    parser.add_argument('--source-sha')
    parser.add_argument('--package-sha')
    args = parser.parse_args()
    values = (args.stage, args.package, args.source_sha, args.package_sha)
    explicit = any(v is not None for v in values)
    if explicit:
        if not all(v is not None for v in values):
            parser.error('Provide stage, package, source-sha and package-sha together')
        if not all(re.fullmatch(r'[0-9a-fA-F]{64}', v) for v in values[2:]):
            parser.error('Source and package hashes must be SHA-256 hex values')
        release.STAGE, release.PACKAGE = args.stage.resolve(), args.package.resolve()
        release.SOURCE_SHA, release.PACKAGE_SHA = args.source_sha.upper(), args.package_sha.upper()
    return args.output.resolve(), release.STAGE, release.PACKAGE, release.SOURCE_SHA, release.PACKAGE_SHA, explicit
