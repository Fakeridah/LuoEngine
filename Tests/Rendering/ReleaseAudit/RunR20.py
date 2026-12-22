"""Run the established F5 checks against the pinned r20 publication."""
import argparse
import contextlib
import importlib.util
import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
STAGE = ROOT / 'Out/PublishSource-2eb0608ec77a40e08feb4b64876392fa-stage'
PACKAGE = ROOT / 'Out/release/LuoEngine-preview-20261221-r20'
SOURCE_SHA = 'D55FC69DA7FB72679AF4929CC4FA68DE5EB7C3B25C4C8E9B77FE96ED472D56FB'
PACKAGE_SHA = '1BC2D07A45F029E0DD4548AEC981C80AB2709477E09FE7414190375A1E10CD9E'


def module(name, path):
    spec = importlib.util.spec_from_file_location(name, ROOT / path)
    obj = importlib.util.module_from_spec(spec)
    sys.modules[name] = obj
    spec.loader.exec_module(obj)
    return obj


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output', type=Path)
    out = parser.parse_args().output.resolve()
    out.mkdir(parents=True, exist_ok=False)
    common = module('Run', 'Tests/Rendering/FirstLevelReleaseAudit/Run.py')
    common.STAGE, common.PACKAGE = STAGE, PACKAGE
    common.SOURCE_SHA, common.PACKAGE_SHA = SOURCE_SHA, PACKAGE_SHA
    report = {'scope':'r20 F5 release audit', 'sourceManifestSha256':SOURCE_SHA,
              'packageManifestSha256':PACKAGE_SHA, 'checks':{}}
    try:
        if common.sha(Path(str(STAGE)+'.sources.json')) != SOURCE_SHA:
            raise ValueError('Source manifest changed')
        common.verify_package()
        sys.path.insert(0, str(ROOT / 'Tests/Rendering/Tools'))
        from CompareF5Snapshots import read_manifest, native, managed, compare
        left = read_manifest(ROOT / 'Out/PublishSource-ba4be4a135144bd8984b86d4ea759936-stage.sources.json',
                             '3787a5970a72ed27dfb2582a69681cba1ab9379ede3313505a8abf1862d975cd')
        right = read_manifest(Path(str(STAGE)+'.sources.json'), SOURCE_SHA)
        scene = lambda n: n in {f'Games/LUO/Levels/Test_{s}.json' for s in 'ABC'} or n in (
            'Games/LUO/Levels/FirstLevel.json', 'Games/LUO/LUO.luoproject') or n.startswith('Games/LUO/Content/FirstLevelSurfaces/')
        comparison = {'nativeRendering':compare(left,right,native), 'managedRenderingAndHost':compare(left,right,managed),
                      'sceneResources':compare(left,right,scene),
                      'gameCode':compare(left,right,lambda n:n.startswith('Games/LUO/') and n.endswith('.cs'),False)}
        (out / 'source-comparison.json').write_text(json.dumps(comparison,indent=2)+'\n',encoding='utf-8')
        for label, path in (
            ('first-level','Tests/Rendering/FirstLevelReleaseAudit/Run.py'),
            ('fixed','Tests/Rendering/FixedReleaseAudit/Run.py'),
            ('aa','Tests/Rendering/ProductionAntialiasing/RunRelease.py'),
            ('deferred','Tests/Rendering/ProductionDeferred/RunRelease.py')):
            runner = common if label == 'first-level' else module('r20_' + label.replace('-','_'), path)
            old_argv = sys.argv
            try:
                sys.argv = [path, str(out / label)]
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
    (out / 'run.json').write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
    print(json.dumps(report,indent=2))
    return 0 if report['success'] else 1


if __name__ == '__main__':
    raise SystemExit(main())
