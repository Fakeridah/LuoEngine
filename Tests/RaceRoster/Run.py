from pathlib import Path
import hashlib
import json
import subprocess
import sys

root = Path(__file__).resolve().parents[2]
source = Path('D:/Unity/LUO/Assets/Ridah/RidahPlayer/Movement/GokzPlayerFeatures.cs')
prefab = Path('D:/Unity/LUO/Assets/Ridah/RidahPlayer/Prefabs/Player.prefab')
out = root / 'Out/RaceRoster-20261221-r01'
out.mkdir(exist_ok=False)
files = [root / p for p in ('Games/LUO/Gameplay/RaceSession.cs', 'Tests/Gameplay/RaceDiagnosticsSuite.cs',
         'Tests/RaceRoster/Program.cs', 'Tests/RaceRoster/RaceRoster.csproj', 'Tests/RaceRoster/Run.py')]
files += [source, prefab]


def snapshot():
    return {str(p): hashlib.sha256(p.read_bytes()).hexdigest() for p in files}


def save(name, data):
    (out / name).write_text(json.dumps(data, indent=2, ensure_ascii=False) + '\n', encoding='utf-8')


before = snapshot()
save('sources-before.json', before)
source_text = source.read_text(encoding='utf-8-sig')
prefab_text = prefab.read_text(encoding='utf-8-sig')
checks = ('public void UnregisterRacer(LZM racer) => raceParticipants.Remove(racer);',
          'if (!raceActive || racer == null || _finishTimes.ContainsKey(racer)) return;',
          'placement = _finishTimes.Count',
          'if (_finishTimes.Count >= Mathf.Max(1, raceParticipants.Count))')
source_ok = all(s in source_text for s in checks) and '  raceParticipants: []' in prefab_text
commands = [['dotnet', 'build', 'Tests/RaceRoster/RaceRoster.csproj', '-c', 'Release'],
            ['dotnet', 'run', '--project', 'Tests/RaceRoster/RaceRoster.csproj', '-c', 'Release', '--no-build']]
results = []
if source_ok:
    for i, command in enumerate(commands):
        with (out / f'step-{i}.log').open('w', encoding='utf-8') as log:
            log.write('Command: ' + subprocess.list2cmdline(command) + '\n')
            log.flush()
            result = subprocess.run(command, cwd=root, stdout=log, stderr=subprocess.STDOUT, check=False)
        results.append({'command': command, 'exitCode': result.returncode})
        if result.returncode:
            break
after = snapshot()
save('sources-after.json', after)
save('batch.json', {'task': 'G-RACE-ROSTER-20261221-01', 'sourceChecksPassed': source_ok,
                    'steps': results, 'sourcesUnchanged': before == after})
ok = source_ok and len(results) == len(commands) and all(r['exitCode'] == 0 for r in results) and before == after
print('Race roster', 'passed' if ok else 'failed', out)
sys.exit(0 if ok else 1)
