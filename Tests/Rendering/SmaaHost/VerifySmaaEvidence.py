"""Verify SMAA reference provenance and GPU/host evidence."""
from pathlib import Path
import argparse,hashlib,json,sys
ROOT=Path(__file__).resolve().parents[3]
HERE=Path(__file__).resolve().parent
EV=HERE/'Evidence-2026-12-20-r01'
sys.path.insert(0,str(ROOT/'Tests/Rendering/Capture'))
from CompareCaptures import read_rgb
def sha(p): return hashlib.sha256(p.read_bytes()).hexdigest()
def main():
 p=argparse.ArgumentParser();p.add_argument('--check-current',action='store_true');args=p.parse_args()
 m=json.loads((EV/'manifest.json').read_text(encoding='utf-8'))
 for n,h in m['files'].items():
  if sha(EV/n)!=h: raise ValueError('Evidence hash mismatch: '+n)
 bridge=json.loads((EV/'bridge-manifest.json').read_text(encoding='utf-8-sig'))
 for key,n in [('probeSha256','BridgeProbe.cs.txt'),('contractSha256','PatchedRenderContracts.cs.txt'),
               ('bridgeSha256','PatchedRendererBridge.cs.txt'),('sourceManifestSha256','source-manifest.json')]:
  if bridge[key]!=sha(EV/n): raise ValueError('Bridge provenance mismatch: '+n)
 native=json.loads((EV/'native-manifest.json').read_text(encoding='utf-8-sig'))
 sources=json.loads((EV/'source-manifest.json').read_text(encoding='utf-8-sig'))['files']
 if native['captureSha256']!=bridge['captureNativeSha256']: raise ValueError('Native binary mismatch')
 for n,h in native['inputs'].items():
  if n.startswith(('Engine/Shaders/','Engine/Native/src/renderer','Engine/Native/include/luo_api.h',
                   'Engine/Managed/Luo.Rendering/','Tests/Rendering/RenderingTests.cpp','Tests/Rendering/CaptureNative.cpp')):
   if sources.get(n)!=h: raise ValueError('Native source mismatch: '+n)
 upstream=json.loads((EV/'upstream.json').read_text(encoding='utf-8'))
 for n,h in upstream['sha256'].items():
  if sources.get(n)!=h: raise ValueError('Upstream source mismatch: '+n)
 a=read_rgb(EV/'smaa-off.png',512,384);b=read_rgb(EV/'smaa-1x.png',512,384);f=read_rgb(EV/'smaa-fxaa.png',512,384)
 count=lambda x,y:sum(max(abs(x[i+j]-y[i+j]) for j in range(3))>8 for i in range(0,len(x),3))
 r=m['result']
 if count(a,b)!=r['pixelsOver8'] or count(f,b)!=r['fxaaDifferencesOver8'] or not r['restore'] or not r['planReset']:
  raise ValueError('GPU result mismatch')
 if 'All rendering checks passed.' not in (EV/'rendering-tests.log').read_text(encoding='utf-8-sig'):
  raise ValueError('Native test result mismatch')
 if args.check_current:
  for n,h in upstream['sha256'].items():
   if sha(ROOT/n)!=h: raise ValueError('Upstream source changed: '+n)
  for n in ['Engine/Shaders/SmaaPass.hlsl','Engine/Shaders/Post.hlsl','Engine/Native/src/renderer.cpp',
            'Engine/Native/include/luo_api.h','Engine/Managed/Luo.Rendering/Renderer.cs',
            'Engine/Managed/Luo.Rendering/Native.cs','Tests/Rendering/RenderingTests.cpp',
            'Tests/Rendering/SmaaHost/BridgeProbe.cs.template']:
   if sha(ROOT/n)!=sources[n]: raise ValueError('SMAA source changed: '+n)
  for n,key in [('Engine/Managed/Luo.Engine/RenderContracts.cs','contractSha256'),
                ('Apps/Player/RendererBridge.cs','bridgeSha256')]:
   if sha(ROOT/n) not in (sources[n],bridge[key]): raise ValueError('Shared source changed: '+n)
 print('SMAA evidence verified:',r['pixelsOver8'],'pixels, FXAA differences:',r['fxaaDifferencesOver8'])
if __name__=='__main__':main()
