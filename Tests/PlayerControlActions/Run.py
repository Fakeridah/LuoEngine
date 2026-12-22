from pathlib import Path
import hashlib, json, os, subprocess, sys, time
root=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(root/'Tools'))
from VerifyPublishSources import current_inputs
out=root/'Out/GameplayPlayerControlActions-20261221-r01'
out.mkdir(exist_ok=False)
def snapshot():
    data=current_inputs()
    for p in [root/'Tests/PlayerControlActions/Program.cs',root/'Tests/PlayerControlActions/PlayerControlActions.csproj',
              root/'Tests/PlayerControlActions/Run.py',root/'Tests/Gameplay/BoxTestWorld.cs']:
        data[p.relative_to(root).as_posix()]=hashlib.sha256(p.read_bytes()).hexdigest()
    return data
def save(name,data):
    (out/name).write_text(json.dumps(data,indent=2,sort_keys=True)+'\n',encoding='utf-8')
before=snapshot()
save('sources-before.json',before)
cmd=['dotnet','run','--project','Tests/PlayerControlActions/PlayerControlActions.csproj','-c','Release']
with (out/'test.log').open('w',encoding='utf-8') as log:
    log.write('Command: '+subprocess.list2cmdline(cmd)+'\n'); log.flush()
    result=subprocess.run(cmd,cwd=root,stdout=log,stderr=subprocess.STDOUT,check=False)
after=snapshot()
save('sources-after.json',after)
same=before==after
save('batch.json',{'task':'G-PLAYER-CONTROL-ACTIONS-20261221-01','command':cmd,
    'exitCode':result.returncode,'sourcesUnchanged':same,'sourceCount':len(before),
    'scope':'Scene player control actions and box collision; no native or window test'})
print('test exit',result.returncode,'sources unchanged',same,'log',out/'test.log')
sys.exit(0 if result.returncode==0 and same else 1)
