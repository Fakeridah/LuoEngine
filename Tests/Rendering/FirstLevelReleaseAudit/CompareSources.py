"""Compare the recorded r18/r19 rendering inputs and first-level resources."""
import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / 'Tests/Rendering/Tools'))
from CompareF5Snapshots import read_manifest, native, managed, compare

LEFT = ROOT / 'Out/PublishSource-cdc1b7cd93534569831de1d7365bd104-stage.sources.json'
RIGHT = ROOT / 'Out/PublishSource-ba4be4a135144bd8984b86d4ea759936-stage.sources.json'
LEFT_SHA = '3226e17f0a8214f11a9830e9ad7752b6020b8e6ffd6b1a757e3e0820811ce114'
RIGHT_SHA = '3787a5970a72ed27dfb2582a69681cba1ab9379ede3313505a8abf1862d975cd'


def main():
    if len(sys.argv) != 2:
        return 2
    left, right = read_manifest(LEFT, LEFT_SHA), read_manifest(RIGHT, RIGHT_SHA)
    def first_level(name):
        return name in ('Games/LUO/LUO.luoproject', 'Games/LUO/Levels/FirstLevel.json') or name.startswith('Games/LUO/Content/FirstLevelSurfaces/')
    def fixed(name):
        return name in {f'Games/LUO/Levels/Test_{scene}.json' for scene in 'ABC'}
    report = {'scope': 'Recorded inputs only. Runtime image evidence is separate.',
              'r18ManifestSha256': LEFT_SHA, 'r19ManifestSha256': RIGHT_SHA,
              'nativeRendering': compare(left, right, native),
              'managedRenderingAndHost': compare(left, right, managed),
              'firstLevelResources': compare(left, right, first_level),
              'fixedSceneData': compare(left, right, fixed),
              'gameCode': compare(left, right, lambda n: n.startswith('Games/LUO/') and n.endswith('.cs'), False)}
    Path(sys.argv[1]).write_text(json.dumps(report, indent=2) + '\n', encoding='utf-8')
    print(json.dumps({k: {a:b for a,b in v.items() if a != 'changed'} for k,v in report.items() if isinstance(v,dict)}))
    return 0


if __name__ == '__main__':
    sys.exit(main())
