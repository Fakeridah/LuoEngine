"""Verify archived scale and FSR GPU results."""
from pathlib import Path
import argparse,hashlib,json,sys
ROOT=Path(__file__).resolve().parents[3]
sys.path.insert(0,str(ROOT/'Tests/Rendering/Capture'))
from CompareCaptures import read_rgb
EVIDENCE=Path(__file__).resolve().parent/'Evidence-2026-12-20-r01'
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def main():
 parser=argparse.ArgumentParser()
 parser.add_argument('--check-current',action='store_true')
 args=parser.parse_args()
 m=json.loads((EVIDENCE/'manifest.json').read_text(encoding='utf-8'))
 for n,h in m['files'].items():
  if sha(EVIDENCE/n)!=h:raise ValueError('Evidence hash mismatch: '+n)
 a=read_rgb(EVIDENCE/'scale-linear.png',512,384);b=read_rgb(EVIDENCE/'scale-fsr1.png',512,384)
 changed=sum(max(abs(a[i+j]-b[i+j]) for j in range(3))>8 for i in range(0,len(a),3))
 if changed!=m['result']['pixelsOver8'] or not m['result']['restore'] or not m['result']['planReset']:
  raise ValueError('GPU result mismatch')
 if args.check_current:
  inputs=json.loads((EVIDENCE/'native-manifest.json').read_text(encoding='utf-8-sig'))['inputs']
  names=['Engine/Native/src/renderer.cpp','Engine/Native/include/luo_api.h',
   'Engine/Managed/Luo.Rendering/Native.cs','Engine/Managed/Luo.Rendering/Renderer.cs',
   'Engine/Shaders/Post.hlsl','Engine/Shaders/Upscale.hlsl','Engine/Shaders/ffx_a.hlsl',
   'Engine/Shaders/ffx_fsr1.hlsl','Tests/Rendering/RenderingTests.cpp']
  for n in names:
   if sha(ROOT/n)!=inputs[n]:raise ValueError('Renderer source changed: '+n)
  if sha(Path(__file__).resolve().parent/'BridgeProbe.cs.template')!=sha(EVIDENCE/'BridgeProbe.cs.txt'):
   raise ValueError('Probe changed')
 print('Scale evidence verified, pixels over 8:',changed)
if __name__=='__main__':main()
