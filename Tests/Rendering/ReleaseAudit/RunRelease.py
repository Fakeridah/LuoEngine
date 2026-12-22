"""Run the F5 publication checks on a specified frozen source and package."""
import argparse
import contextlib
import json
import subprocess
import sys
from pathlib import Path

from RunR20 import ROOT, module


def source_check_command(stage):
    return [sys.executable, '-B', str(ROOT / 'Tests/Rendering/CombinedParity/PrepareProduction.py'),
            'verify', str(stage), '--check-current']


def check_source(out, report, phase, stage):
    command = source_check_command(stage)
    with (out / ('source-' + phase + '.log')).open('wb') as log:
        result = subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT)
    report.setdefault('sourceChecks', []).append({'phase': phase, 'command': command, 'exitCode': result.returncode})
    if result.returncode:
        raise RuntimeError('Current source verification failed: ' + phase)


def runner_arguments(label, path, output, common):
    args = [path, str(output)]
    if label in ('fixed', 'aa', 'deferred'):
        args += ['--stage', str(common.STAGE), '--package', str(common.PACKAGE),
                 '--source-sha', common.SOURCE_SHA, '--package-sha', common.PACKAGE_SHA]
    return args


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output', type=Path, help='New output directory')
    parser.add_argument('--stage', type=Path, required=True)
    parser.add_argument('--package', type=Path, required=True)
    parser.add_argument('--source-sha', required=True)
    parser.add_argument('--package-sha', required=True)
    parser.add_argument('--previous-manifest', type=Path, required=True)
    parser.add_argument('--previous-sha', required=True)
    args = parser.parse_args()
    out = args.output.resolve()
    out.mkdir(parents=True, exist_ok=False)
    common = module('Run', 'Tests/Rendering/FirstLevelReleaseAudit/Run.py')
    common.STAGE, common.PACKAGE = args.stage.resolve(), args.package.resolve()
    common.SOURCE_SHA, common.PACKAGE_SHA = args.source_sha.upper(), args.package_sha.upper()
    report = {'scope':args.package.name + ' F5 release audit', 'sourceManifestSha256':common.SOURCE_SHA,
              'packageManifestSha256':common.PACKAGE_SHA, 'checks':{}}
    source_checked = False
    try:
        if common.sha(Path(str(common.STAGE)+'.sources.json')) != common.SOURCE_SHA:
            raise ValueError('Source manifest changed')
        common.verify_package()
        check_source(out, report, 'before', common.STAGE)
        source_checked = True
        sys.path.insert(0, str(ROOT / 'Tests/Rendering/Tools'))
        from CompareF5Snapshots import read_manifest, native, managed, compare
        left = read_manifest(args.previous_manifest.resolve(), args.previous_sha)
        right = read_manifest(Path(str(common.STAGE)+'.sources.json'), common.SOURCE_SHA)
        scene = lambda n: n in {f'Games/LUO/Levels/Test_{s}.json' for s in 'ABC'} or n in (
            'Games/LUO/Levels/FirstLevel.json', 'Games/LUO/LUO.luoproject') or n.startswith('Games/LUO/Content/FirstLevelSurfaces/')
        comparison = {'previousManifestSha256':args.previous_sha.lower(), 'sourceManifestSha256':common.SOURCE_SHA,
                      'nativeRendering':compare(left,right,native), 'managedRenderingAndHost':compare(left,right,managed),
                      'sceneResources':compare(left,right,scene),
                      'gameCode':compare(left,right,lambda n:n.startswith('Games/LUO/') and n.endswith('.cs'),False)}
        (out / 'source-comparison.json').write_text(json.dumps(comparison,indent=2)+'\n',encoding='utf-8')
        for label, path in (
            ('first-level','Tests/Rendering/FirstLevelReleaseAudit/Run.py'),
            ('fixed','Tests/Rendering/FixedReleaseAudit/Run.py'),
            ('aa','Tests/Rendering/ProductionAntialiasing/RunRelease.py'),
            ('deferred','Tests/Rendering/ProductionDeferred/RunRelease.py')):
            runner = common if label == 'first-level' else module('release_' + label.replace('-','_'), path)
            old_argv = sys.argv
            try:
                sys.argv = runner_arguments(label, path, out / label, common)
                with (out / (label+'.log')).open('w',encoding='utf-8') as log:
                    with contextlib.redirect_stdout(log), contextlib.redirect_stderr(log):
                        code = runner.main()
                report['checks'][label] = code
            finally:
                sys.argv = old_argv
        report['success'] = all(code == 0 for code in report['checks'].values())
    except Exception as error:
        report['success'] = False
        report['error'] = repr(error)
    finally:
        if source_checked:
            try:
                check_source(out, report, 'after', common.STAGE)
            except Exception as error:
                report['success'] = False
                report['sourceAfterError'] = repr(error)
    (out / 'run.json').write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
    print(json.dumps(report,indent=2))
    return 0 if report['success'] else 1


if __name__ == '__main__':
    raise SystemExit(main())
