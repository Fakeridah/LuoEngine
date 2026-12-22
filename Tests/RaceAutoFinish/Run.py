from pathlib import Path
import hashlib
import json
import subprocess
import sys

root = Path(__file__).resolve().parents[2]
out = root / 'Out/RaceAutoFinish-20261221-r01'
out.mkdir(exist_ok=False)
names = ['Games/LUO/Gameplay/PlayerFeatureSettings.cs', 'Games/LUO/LuoGameModule.cs',
         'Games/LUO/Tools/export_player_features.py', 'Games/LUO/Content/first-level-player-features.json',
         'Games/LUO/Content/first-level-player-features-audit.json', 'Tests/RaceAutoFinish/Program.cs',
         'Tests/RaceAutoFinish/RaceAutoFinish.csproj', 'Tests/RaceAutoFinish/Run.py', 'Tests/Gameplay/BoxTestWorld.cs']
files = [root / name for name in names] + [Path('D:/Unity/LUO/Assets/Ridah/RidahPlayer/Movement/GokzPlayerFeatures.cs'),
         Path('D:/Unity/LUO/Assets/Ridah/RidahPlayer/Prefabs/Player.prefab'), Path('D:/Unity/LUO/Assets/_Recovery/0.unity')]


def snapshot():
    return {str(p): hashlib.sha256(p.read_bytes()).hexdigest() for p in files}


def save(name, data):
    (out / name).write_text(json.dumps(data, indent=2, ensure_ascii=False) + '\n', encoding='utf-8')


before = snapshot()
save('sources-before.json', before)
commands = [[sys.executable, '-B', 'Games/LUO/Tools/export_player_features.py', '--unity-root', 'D:/Unity/LUO', '--check'],
            ['dotnet', 'build', 'Tests/RaceAutoFinish/RaceAutoFinish.csproj', '-c', 'Release'],
            ['dotnet', 'run', '--project', 'Tests/RaceAutoFinish/RaceAutoFinish.csproj', '-c', 'Release', '--no-build']]
results = []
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
save('batch.json', {'task': 'G-RACE-AUTO-FINISH-20261221-01', 'steps': results, 'sourcesUnchanged': before == after})
ok = len(results) == len(commands) and all(r['exitCode'] == 0 for r in results) and before == after
print('Race automatic finish', 'passed' if ok else 'failed')
sys.exit(0 if ok else 1)
