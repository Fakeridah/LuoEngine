"""Verify archived shadow evidence and optionally compare current renderer inputs."""
from pathlib import Path
import argparse, hashlib, json, sys
ROOT=Path(__file__).resolve().parents[3]
sys.path.insert(0,str(ROOT/'Tests/Rendering/Capture'))
from CompareCaptures import read_rgb
EVIDENCE=Path(__file__).resolve().parent/'Evidence-2026-12-20-r02'
def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest()
def main():
    parser=argparse.ArgumentParser()
    parser.add_argument('--check-current',action='store_true')
    args=parser.parse_args()
    manifest=json.loads((EVIDENCE/'manifest.json').read_text(encoding='utf-8'))
    for name,digest in manifest['files'].items():
        if sha(EVIDENCE/name)!=digest: raise ValueError('Evidence hash mismatch: '+name)
    a=read_rgb(EVIDENCE/'shadow-1024.png',512,384)
    b=read_rgb(EVIDENCE/'shadow-4096.png',512,384)
    changed=sum(max(abs(a[i+j]-b[i+j]) for j in range(3))>8 for i in range(0,len(a),3))
    result=manifest['result']
    if changed!=result['pixelsOver8'] or not result['restore'] or not result['planReset']:
        raise ValueError('Bridge result mismatch')
    if args.check_current:
        inputs=json.loads((EVIDENCE/'native-manifest.json').read_text(encoding='utf-8-sig'))['inputs']
        names=['Engine/Native/src/renderer.cpp','Engine/Native/include/luo_api.h',
               'Engine/Managed/Luo.Rendering/Native.cs','Engine/Managed/Luo.Rendering/Renderer.cs',
               'Engine/Shaders/Lit.hlsl','Tests/Rendering/RenderingTests.cpp']
        for name in names:
            if sha(ROOT/name)!=inputs[name]: raise ValueError('Renderer source changed: '+name)
        if sha(Path(__file__).resolve().parent/'BridgeProbe.cs.template')!=sha(EVIDENCE/'BridgeProbe.cs.txt'):
            raise ValueError('Probe changed')
    print('Shadow evidence verified, pixels over 8:',changed)
if __name__=='__main__': main()
