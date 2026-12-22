from pathlib import Path
import hashlib
import json
import subprocess
import sys

root = Path(__file__).resolve().parents[2]
out = root / 'Out/HudTimerOptions-20261221-r01'
out.mkdir(exist_ok=False)
names = ['Games/LUO/Gameplay/PlayerHud.cs', 'Games/LUO/Gameplay/HudScreenPresentation.cs',
         'Games/LUO/Gameplay/HudTimerSettings.cs', 'Games/LUO/Gameplay/CheckpointMenu.cs',
         'Games/LUO/LuoGameModule.HudScreen.cs', 'Games/LUO/LuoGameModule.CheckpointMenu.cs',
         'Games/LUO/LuoGameModule.cs', 'Games/LUO/LUO.Game.csproj', 'Games/LUO/Tools/export_hud_timer.py',
         'Games/LUO/Content/first-level-hud-timer.json', 'Games/LUO/Content/first-level-hud-timer-audit.json',
         'Tests/HudTimerOptions/Program.cs', 'Tests/HudTimerOptions/HudTimerOptions.csproj', 'Tests/HudTimerOptions/Run.py']
files = [root / name for name in names]
unity = Path('D:/Unity/LUO')
audit = json.loads((root / 'Games/LUO/Content/first-level-hud-timer-audit.json').read_text(encoding='utf-8'))
files += [unity / name for name in audit['sourceSha256']]


def snapshot():
    return {str(p): hashlib.sha256(p.read_bytes()).hexdigest() for p in files}


def save(name, data):
    (out / name).write_text(json.dumps(data, indent=2, ensure_ascii=False) + '\n', encoding='utf-8')


before = snapshot()
save('sources-before.json', before)
commands = [[sys.executable, '-B', 'Games/LUO/Tools/export_hud_timer.py', '--unity-root', str(unity), '--check'],
            ['dotnet', 'build', 'Tests/HudTimerOptions/HudTimerOptions.csproj', '-c', 'Release'],
            ['dotnet', 'run', '--project', 'Tests/HudTimerOptions/HudTimerOptions.csproj', '-c', 'Release', '--no-build']]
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
save('batch.json', {'task': 'G-HUD-TIMER-OPTIONS-20261221-01', 'steps': results, 'sourcesUnchanged': before == after})
ok = len(results) == len(commands) and all(r['exitCode'] == 0 for r in results) and before == after
print('HUD timer options', 'passed' if ok else 'failed', out)
sys.exit(0 if ok else 1)
