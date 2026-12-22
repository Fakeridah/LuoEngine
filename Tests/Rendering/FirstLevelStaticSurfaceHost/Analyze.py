"""Measure error distributions for normal-map variants from an archived batch."""
import argparse
import json
from pathlib import Path
import sys
from Run import BASE,STAGE,sha,load,check

def main():
    p=argparse.ArgumentParser();p.add_argument("--batch",type=Path,required=True);a=p.parse_args()
    out=a.batch.resolve(); b=load(out/"batch.json"); target=out/"normal-analysis.json"
    check(not target.exists(),"Analysis already exists")
    sys.path.insert(0,str(STAGE/"Tests/Rendering/Capture"));from CompareCaptures import read_rgb
    reference=read_rgb(BASE/"unity.png",640,360); results={}
    for mode in ("converted","no-normal","flip-normal","flip-x","flip-xy","half-normal","quarter-normal","flip-y-half"):
        name="native-converted.png" if mode=="converted" else "variants/"+mode+".png"
        check(sha(out/name)==b["artifacts"][name],"Image hash")
        img=read_rgb(out/name,640,360)
        diffs=[max(abs(img[i+c]-reference[i+c]) for c in range(3)) for i in range(0,len(img),3)]
        results[mode]={"meanAbsoluteRgb":[sum(abs(img[i+c]-reference[i+c]) for i in range(0,len(img),3))/len(diffs) for c in range(3)],
                       "pixelsOver":{str(t):sum(v>t for v in diffs) for t in (1,2,4,8,16,32,64)},"maximum":max(diffs)}
    data={"batchSha256":sha(out/"batch.json"),"analyzerSha256":sha(Path(__file__)),"results":results}
    target.write_text(json.dumps(data,indent=2)+"\n",encoding="utf-8");print(json.dumps(results))
if __name__=="__main__":
    try: main()
    except (ValueError,OSError,KeyError) as e: print(e,file=sys.stderr);sys.exit(1)
