"""Compare only rendering sources in the sealed r34 and r38 snapshots."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

ROOT=Path(__file__).resolve().parents[3]
OUT=ROOT/'Out'
MANIFESTS=(
    ('PublishSource-af9e3748eaab436d825f3c5ff8f72a43-stage', '38C394B37005E992FEC23A6D46F10B29D5A446A13FC31992A62CF013B88EEDF2'),
    ('PublishSource-7118da11a2354a4bbe3d07c5af4bca9d-stage', '9A16E35808A82BD34BEB170736A2165E56BFF39AD71E7777ADEAAF781D36BCF7'))
def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()
def selected(name):
    return name.startswith(('Engine/Shaders/','Engine/Managed/Luo.Rendering/','Engine/Native/src/renderer')) or name in (
        'Engine/Native/include/luo_api.h','Apps/Player/RendererBridge.cs',
        'Engine/Managed/Luo.Engine/RenderContracts.cs','Engine/Managed/Luo.Engine/SceneLighting.cs')
def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output',type=Path)
    out=parser.parse_args().output.resolve();out.relative_to(OUT)
    snapshots=[]
    for stage,expected in MANIFESTS:
        manifest=OUT/(stage+'.sources.json')
        if digest(manifest)!=expected: raise ValueError('Manifest changed: '+stage)
        files=json.loads(manifest.read_text(encoding='utf-8-sig'))['files']
        selected_files={k:v.upper() for k,v in files.items() if selected(k)}
        for name,sha in selected_files.items():
            path=(OUT/stage/name).resolve();path.relative_to(OUT/stage)
            if digest(path)!=sha: raise ValueError('Snapshot file changed: '+name)
        snapshots.append(selected_files)
    a,b=snapshots
    changes={k:{'r34':a.get(k),'r38':b.get(k)} for k in sorted(set(a)|set(b)) if a.get(k)!=b.get(k)}
    report={'passed':True,'scope':'Rendering source hashes only. No scene or image equivalence implied.',
            'r34Count':len(a),'r38Count':len(b),'matching':sum(a.get(k)==b.get(k) for k in set(a)|set(b)),
            'shaderChanges':[k for k in changes if k.startswith('Engine/Shaders/')],
            'changes':changes,'manifestSha256':[x[1] for x in MANIFESTS]}
    out.mkdir(parents=True,exist_ok=False)
    (out/'analysis.json').write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
    print(json.dumps({k:report[k] for k in ('passed','matching','shaderChanges')}))
    return 0
if __name__=='__main__':
    sys.exit(main())
