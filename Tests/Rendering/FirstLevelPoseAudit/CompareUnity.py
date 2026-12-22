"""Compare the r18 default first frame with the archived Unity edit-mode view."""
import argparse
import hashlib
import json
import math
from pathlib import Path
import sys

ROOT=Path(__file__).resolve().parents[3]
sys.path.insert(0,str(ROOT/'Tests/Rendering/Capture'))
from CompareCaptures import read_rgb, write_rgb


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def load(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('pose',type=Path)
    parser.add_argument('capture',type=Path)
    parser.add_argument('reference',type=Path)
    parser.add_argument('unity_root',type=Path)
    parser.add_argument('output',type=Path)
    args=parser.parse_args()
    batch=load(args.reference/'batch.json')
    for name in ('pose.json','unity.png'):
        if sha(args.reference/name)!=batch['artifacts'][name]:
            raise ValueError('Archived reference changed: '+name)
    for name in ('Assets/_Recovery/0.unity','ProjectSettings/GraphicsSettings.asset','ProjectSettings/QualitySettings.asset'):
        if sha(args.unity_root/name)!=batch['unitySettingsAndScene'][name]:
            raise ValueError('Unity source changed: '+name)
    current,reference=load(args.pose),load(args.reference/'pose.json')
    positionError=math.sqrt(sum((current['position'][k]-reference['position'][k])**2 for k in 'xyz'))
    a=[current['rotation'][k] for k in 'xyzw']; b=[reference['rotation'][k] for k in 'xyzw']
    rotationError=min(math.sqrt(sum((x-s*y)**2 for x,y in zip(a,b))) for s in (-1,1))
    projectionError=max(abs(current[k]-reference[k]) for k in ('verticalFov','near','far'))
    if current['level']!='luo.first-level' or positionError>1e-5 or rotationError>1e-5 or projectionError>1e-5:
        raise ValueError(f'Pose mismatch: {positionError}, {rotationError}, {projectionError}')
    image=args.capture/'first-level.png'; original=args.reference/'unity.png'
    rgb=read_rgb(image,640,360); unity=read_rgb(original,640,360)
    diff=[abs(x-y) for x,y in zip(rgb,unity)]
    over=sum(max(diff[i:i+3])>8 for i in range(0,len(diff),3))
    mae=[sum(diff[c::3])/(640*360) for c in range(3)]
    args.output.mkdir(exist_ok=False)
    write_rgb(args.output/'difference-x4.png',640,360,bytes(min(255,x*4) for x in diff))
    report=dict(scope='r18 default initialization frame versus archived Unity edit-mode camera',
                poseErrors=dict(position=positionError,rotation=rotationError,projection=projectionError),
                meanAbsoluteRgb=mae,meanAbsSrgb=sum(mae)/(3*255),maxChannelDifference=max(diff),
                pixelsOver8=over,fractionOver8=over/(640*360),
                hashes=dict(pose=sha(args.pose),candidate=sha(image),referencePose=sha(args.reference/'pose.json'),
                            unity=sha(original),referenceBatch=sha(args.reference/'batch.json')))
    (args.output/'comparison.json').write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
    print(json.dumps(report,indent=2))


if __name__=='__main__':
    main()
