"""Compare the current residual with the archived static-surface conversion."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

ROOT=Path(__file__).resolve().parents[3]
sys.path.insert(0,str(ROOT/'Tests/Rendering/Capture'))
from CompareCaptures import read_rgb, write_rgb

W,H=640,360


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('current',type=Path)
    parser.add_argument('reference',type=Path)
    parser.add_argument('historical',type=Path)
    parser.add_argument('output',type=Path)
    args=parser.parse_args()
    batch=json.loads((args.reference/'batch.json').read_text(encoding='utf-8-sig'))
    old_batch=json.loads((args.historical/'batch.json').read_text(encoding='utf-8-sig'))
    ref=args.reference/'unity.png'; old=args.historical/'native-converted.png'; current=args.current/'first-level.png'
    if sha(ref)!=batch['artifacts']['unity.png'] or sha(old)!=old_batch['artifacts']['native-converted.png']:
        raise ValueError('Archived image hash mismatch')
    old_pose=json.loads((args.historical/'pose.json').read_text(encoding='utf-8-sig'))
    ref_pose=json.loads((args.reference/'pose.json').read_text(encoding='utf-8-sig'))
    if any(old_pose[k]!=ref_pose[k] for k in ('position','rotation','verticalFov','near','far','width','height')):
        raise ValueError('Historical pose differs from reference')
    a,b,c=(read_rgb(p,W,H) for p in (current,ref,old))
    old_over=sum(max(abs(c[i+j]-b[i+j]) for j in range(3))>8 for i in range(0,len(b),3))
    if old_over!=old_batch['metrics']['converted']['pixelsOver8']:
        raise ValueError('Historical comparison does not reproduce its archived metric')
    tiles=[]; shared=added=removed=0; current32=old32=0
    for ty in range(6):
        for tx in range(8):
            total=old_total=over=old_over=0
            for y in range(ty*60,(ty+1)*60):
                for x in range(tx*80,(tx+1)*80):
                    i=(y*W+x)*3
                    d=[abs(a[i+j]-b[i+j]) for j in range(3)]
                    e=[abs(c[i+j]-b[i+j]) for j in range(3)]
                    dm,em=max(d),max(e)
                    total+=sum(d); old_total+=sum(e); over+=dm>8; old_over+=em>8
                    shared+=dm>8 and em>8; added+=dm>8 and em<=8; removed+=dm<=8 and em>8
                    current32+=dm>32; old32+=em>32
            tiles.append(dict(x=tx*80,y=ty*60,width=80,height=60,mae=total/(80*60*3),
                              historicalMae=old_total/(80*60*3),pixelsOver8=over,historicalPixelsOver8=old_over))
    difference=[abs(x-y) for x,y in zip(a,c)]
    report=dict(scope='Spatial comparison of archived first-level images',
                hashes=dict(current=sha(current),unity=sha(ref),historical=sha(old)),
                currentVsHistorical=dict(meanAbsRgb=sum(difference)/len(difference),max=max(difference),
                    pixelsOver8=sum(max(difference[i:i+3])>8 for i in range(0,len(difference),3))),
                unityResidual=dict(sharedOver8=shared,currentOnlyOver8=added,historicalOnlyOver8=removed,
                    currentOver32=current32,historicalOver32=old32),tiles=tiles)
    args.output.mkdir(exist_ok=False)
    (args.output/'residual.json').write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
    write_rgb(args.output/'current-vs-historical-x4.png',W,H,bytes(min(255,d*4) for d in difference))
    print(json.dumps({k:v for k,v in report.items() if k not in ('tiles','hashes')},indent=2))


if __name__=='__main__':
    main()
