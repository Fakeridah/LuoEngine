"""Record the failed shadow-isolation restoration check without rerunning it."""
import hashlib
import json
from pathlib import Path
import sys
ROOT=Path(__file__).resolve().parents[3]
sys.path.insert(0,str(ROOT/"Tests/Rendering/Capture"))
from CompareCaptures import read_rgb
OUT=ROOT/"Out/FirstLevelShadowIsolation-20261220-r02"
SURFACE=ROOT/"Out/FirstLevelStaticSurface-20261220-r05"
BASE=ROOT/"Out/FirstLevelReference-20261220-r05"
def sha(p): return hashlib.sha256(p.read_bytes()).hexdigest()
def diff(a,b):
    x,y=read_rgb(a,640,360),read_rgb(b,640,360)
    return {"pixelsOver8":sum(max(abs(x[i+j]-y[i+j]) for j in range(3))>8 for i in range(0,len(x),3)),
            "meanAbsoluteRgb":[sum(abs(x[i+j]-y[i+j]) for i in range(0,len(x),3))/(640*360) for j in range(3)]}
def main():
    dest=OUT/"failure-diagnostic.json"
    if dest.exists(): raise ValueError("Diagnostic already exists")
    pairs={"nativeBaseline":(OUT/"native-shadow.png",SURFACE/"native-converted.png"),
        "unityBaseline":(OUT/"unity-shadow.png",BASE/"unity.png"),
        "unityRestoration":(OUT/"unity-shadow.png",OUT/"unity-restored.png"),
        "shadowOn":(OUT/"native-shadow.png",OUT/"unity-shadow.png"),
        "shadowOff":(OUT/"native-no-shadow.png",OUT/"unity-no-shadow.png")}
    result={"status":"failed-restoration-exact-match","batchSha256":sha(OUT/"batch.json"),"analyzerSha256":sha(Path(__file__)),
            "metrics":{k:diff(*v) for k,v in pairs.items()},"images":{str(p.name):sha(p) for v in pairs.values() for p in v if p.parent==OUT}}
    dest.write_text(json.dumps(result,indent=2)+"\n",encoding="utf-8");print(json.dumps(result["metrics"]))
if __name__=="__main__": main()
