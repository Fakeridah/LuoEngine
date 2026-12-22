"""Reproduce and seal the historical per-surface normal analysis."""
import argparse
from datetime import datetime
import difflib
import hashlib
import json
from pathlib import Path
import subprocess
import sys

ROOT=Path(__file__).resolve().parents[3]
HERE=Path(__file__).resolve().parent
OLD=ROOT/"Out/FirstLevelStaticSurface-20261220-r05"
OLD_STAGE=ROOT/"Out/FirstLevelReference-20261220-r05/stage"
NEW_STAGE=ROOT/"Out/PublishSource-89009086cf9149468b40d49b004015c6-stage"

def sha(p): return hashlib.sha256(p.read_bytes()).hexdigest().upper()
def load(p): return json.loads(p.read_text(encoding="utf-8-sig"))
def dump(p,data): p.write_text(json.dumps(data,indent=2,ensure_ascii=False)+"\n",encoding="utf-8")

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output",type=Path)
    out=parser.parse_args().output.resolve()
    out.relative_to(ROOT/"Out")
    out.mkdir(parents=True,exist_ok=False)
    report={"scope":"Historical normal variants grouped by estimated surfaces and faces",
            "started":datetime.now().astimezone().isoformat(),"steps":[]}
    def run(name,args):
        with (out/(name+".log")).open("wb") as log:
            result=subprocess.run([str(a) for a in args],cwd=ROOT,stdout=log,stderr=subprocess.STDOUT)
        report["steps"].append({"name":name,"arguments":[str(a) for a in args],"exitCode":result.returncode})
        if result.returncode: raise RuntimeError(name+" failed")
    try:
        run("unit-tests",[sys.executable,"-B",HERE/"TestAnalyze.py"])
        run("objects",[sys.executable,"-B",HERE/"Analyze.py",out/"objects"])
        run("faces",[sys.executable,"-B",HERE/"AnalyzeFaces.py",out/"faces"])
        for current,previous in (("objects","Out/FirstLevelNormalResidualR32-20261221-01"),
                                 ("faces","Out/FirstLevelNormalFacesR32-20261221-01")):
            if sha(out/current/"results.json")!=sha(ROOT/previous/"results.json"):
                raise ValueError("Repeated analysis differs: "+current)
        old=load(OLD/"sources.json")
        new_manifest=Path(str(NEW_STAGE)+".sources.json")
        if sha(new_manifest)!="4A76882F065D35B98AE7324E11196969BAE06633AEAEC5CA647680C514828D4E":
            raise ValueError("New source manifest changed")
        new=load(new_manifest)["files"]
        comparisons=[]
        for name in ("Engine/Shaders/Lit.hlsl","Engine/Managed/Luo.Rendering/UnityPrimitiveGeometry.cs",
                     "Engine/Managed/Luo.Rendering/UnityPlaneGeometry.cs","Engine/Native/src/renderer.cpp",
                     "Engine/Managed/Luo.Rendering/Renderer.cs"):
            a,b=OLD_STAGE/name,NEW_STAGE/name
            if sha(a)!=old["frozen/"+name].upper() or sha(b)!=new[name].upper():
                raise ValueError("Source file changed: "+name)
            delta=[]
            if sha(a)!=sha(b):
                delta=[line for line in difflib.unified_diff(a.read_text(encoding="utf-8-sig").splitlines(),
                      b.read_text(encoding="utf-8-sig").splitlines(),n=2)
                      if line.startswith(("+","-","@@"))]
            comparisons.append({"path":name,"oldSha256":sha(a),"newSha256":sha(b),"diff":delta})
        dump(out/"source-comparison.json",{"files":comparisons,
             "historicalModeDefinition":"Current test host applies flip-normal to Y only. Its original source was not separately frozen in the historical batch."})
        data=load(out/"faces/results.json")
        summary=[]
        for face in data["faces"]:
            i=face["label"]
            if not data["results"]["converted"][i]["pixels"]: continue
            summary.append({"objectIndex":face["objectIndex"],"face":face["face"],
              "variants":{mode:{k:rows[i][k] for k in ("pixels","meanAbsoluteRgbAverage","over8","over32","over64","peak")}
                          for mode,rows in data["results"].items()}})
        dump(out/"face-summary.json",summary)
        report["success"]=True
    except Exception as error:
        report["success"]=False
        report["error"]=repr(error)
    report["finished"]=datetime.now().astimezone().isoformat()
    dump(out/"run.json",report)
    files=[p for p in list(HERE.glob("*"))+list(out.rglob("*")) if p.is_file() and p!=out/"manifest.json"]
    dump(out/"manifest.json",{"scope":report["scope"],
        "files":{p.relative_to(ROOT).as_posix():sha(p) for p in sorted(files)}})
    print(json.dumps(report,indent=2))
    return 0 if report["success"] else 1

if __name__=="__main__":
    raise SystemExit(main())
