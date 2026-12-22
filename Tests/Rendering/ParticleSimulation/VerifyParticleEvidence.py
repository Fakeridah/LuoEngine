"""Verify particle simulation and archived GPU bridge evidence."""
from pathlib import Path
import argparse,hashlib,json,sys
ROOT=Path(__file__).resolve().parents[3]
HERE=Path(__file__).resolve().parent
EVIDENCE=HERE/'Evidence-2026-12-20-r02'
sys.path.insert(0,str(ROOT/'Tests/Rendering/Capture'))
from CompareCaptures import read_rgb

def sha(p):
    return hashlib.sha256(p.read_bytes()).hexdigest()

def main():
    parser=argparse.ArgumentParser()
    parser.add_argument('--check-current',action='store_true')
    args=parser.parse_args()
    m=json.loads((EVIDENCE/'manifest.json').read_text(encoding='utf-8'))
    for n,h in m['files'].items():
        if sha(EVIDENCE/n)!=h: raise ValueError('Evidence hash mismatch: '+n)
    bridge=json.loads((EVIDENCE/'bridge-manifest.json').read_text(encoding='utf-8-sig'))
    checks={'probeSha256':'BridgeProbe.cs.txt','contractSha256':'PatchedRenderContracts.cs.txt',
            'bridgeSha256':'PatchedRendererBridge.cs.txt','sourceManifestSha256':'source-manifest.json'}
    for key,name in checks.items():
        if bridge[key]!=sha(EVIDENCE/name): raise ValueError('Bridge provenance mismatch: '+name)
    native=json.loads((EVIDENCE/'native-manifest.json').read_text(encoding='utf-8-sig'))
    sources=json.loads((EVIDENCE/'source-manifest.json').read_text(encoding='utf-8-sig'))['files']
    if native['captureSha256']!=bridge['captureNativeSha256']:
        raise ValueError('Native capture binary provenance mismatch')
    for name in ['Engine/Native/src/renderer.cpp','Tests/Rendering/CaptureNative.cpp',
                 'Engine/Native/include/luo_api.h','Engine/Native/src/renderer_particles.h','Engine/Shaders/Lit.hlsl']:
        if native['inputs'][name]!=sources[name]: raise ValueError('Native source mismatch: '+name)
    a=read_rgb(EVIDENCE/'particles-start.png',512,384)
    b=read_rgb(EVIDENCE/'particles-later.png',512,384)
    changed=sum(max(abs(a[i+j]-b[i+j]) for j in range(3))>8 for i in range(0,len(a),3))
    visible=sum(max(a[i:i+3])>20 for i in range(0,len(a),3))
    result=m['result']
    if changed!=result['pixelsOver8'] or visible!=result['visiblePixels'] or not result['expired'] or not result['planReset']:
        raise ValueError('GPU result mismatch')
    if '8 passed, 0 failed' not in (EVIDENCE/'unit-test.log').read_text(encoding='utf-8-sig'):
        raise ValueError('Unit test result mismatch')
    if args.check_current:
        sources=json.loads((EVIDENCE/'source-manifest.json').read_text(encoding='utf-8-sig'))['files']
        names=['Engine/Managed/Luo.Engine/SceneParticles.cs',
               'Engine/Managed/Luo.Rendering/Renderer.cs','Engine/Managed/Luo.Rendering/Native.cs',
               'Engine/Native/src/renderer.cpp','Engine/Native/include/luo_api.h',
               'Tests/Rendering/ParticleSimulation/Program.cs',
               'Tests/Rendering/ParticleSimulation/Luo.ParticleSimulation.Tests.csproj',
               'Tests/Rendering/ParticleSimulation/BridgeProbe.cs.template']
        for n in names:
            if sha(ROOT/n)!=sources[n]: raise ValueError('Particle source changed: '+n)
        for n,key in [('Engine/Managed/Luo.Engine/RenderContracts.cs','contractSha256'),
                      ('Apps/Player/RendererBridge.cs','bridgeSha256')]:
            if sha(ROOT/n) not in (sources[n],bridge[key]):
                raise ValueError('Shared source changed beyond recorded baseline or patch: '+n)
    print('Particle evidence verified, pixels over 8:',changed)

if __name__=='__main__': main()
