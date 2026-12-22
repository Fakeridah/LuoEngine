"""Audit a published package against the archived first-level material samples."""
import argparse
from pathlib import Path

import Audit


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output', type=Path, help='New report file')
    parser.add_argument('--package', type=Path, required=True)
    parser.add_argument('--package-sha', required=True)
    args = parser.parse_args()
    Audit.PACKAGE = args.package.resolve()
    Audit.PACKAGE_SHA = args.package_sha
    report = Audit.audit()
    with args.output.open('x', encoding='utf-8') as output:
        import json
        json.dump(report, output, indent=2)
        output.write('\n')
    print('Objects', len(report['objects']), 'texture references',
          sum(len(row['channels']) for row in report['objects']), 'issues', len(report['issues']))
    return int(not report['passed'])


if __name__ == '__main__':
    raise SystemExit(main())
