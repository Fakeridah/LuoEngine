"""Reproduce the pinned r32 offline static-surface attribution and seal evidence."""
import argparse
from datetime import datetime
import hashlib
import json
from pathlib import Path
import subprocess
import sys

ROOT=Path(__file__).resolve().parents[3]
HERE=Path(__file__).resolve().parent

def sha(p):
    return hashlib.sha256(p.read_bytes()).hexdigest().upper()

def load(p):
    return json.loads(p.read_text(encoding="utf-8-sig"))

def dump(p,data):
    p.write_text(json.dumps(data,indent=2,ensure_ascii=False)+"\n",encoding="utf-8")

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output",type=Path)
    out=parser.parse_args().output.resolve()
    out.relative_to(ROOT/"Out")
    out.mkdir(parents=True,exist_ok=False)
    report={"scope":"r32 offline surface attribution","started":datetime.now().astimezone().isoformat(),"steps":[]}
    def run(name,args):
        with (out/(name+".log")).open("wb") as log:
            p=subprocess.run([str(a) for a in args],cwd=ROOT,stdout=log,stderr=subprocess.STDOUT)
        report["steps"].append({"name":name,"arguments":[str(a) for a in args],"exitCode":p.returncode})
        if p.returncode: raise RuntimeError(name+" failed")
    try:
        run("unit-tests",[sys.executable,"-B",HERE/"TestAnalyze.py"])
        run("analysis",[sys.executable,"-B",HERE/"Analyze.py",out/"analysis"])
        previous=ROOT/"Out/FirstLevelSurfaceAttributionR32-20261221-02"
        for name in ("results.json","surface-index.png"):
            if sha(out/"analysis"/name)!=sha(previous/name):
                raise ValueError("Offline reproduction differs: "+name)
        level=ROOT/"Out/release/LuoEngine-preview-20261221-r32/Games/LUO/Levels/FirstLevel.json"
        audit=ROOT/"Out/FirstLevelImportAuditR24-20261221-r01/report.json"
        a=load(audit)
        if not a["passed"] or a["levelSha256"].upper()!=sha(level):
            raise ValueError("Material audit does not match published level")
        objects=load(level)["objects"]
        if len(objects)!=len(a["objects"]): raise ValueError("Material object count differs")
        counts=load(out/"analysis/results.json")["objects"]
        priorities=[]
        for row in sorted(counts,key=lambda x:-x["over8"]):
            i=row["objectIndex"]
            if not row["over8"]: continue
            material=a["objects"][i]
            if material["object"]!=objects[i]["name"]: raise ValueError("Object order differs")
            priorities.append({"objectIndex":i,"name":objects[i]["name"],"over8":row["over8"],
                               "over8OnBoundary":row["over8OnBoundary"],"over32":row["over32"],
                               "peak":row["maxChannelDifference"],"bounds":row["over8BoundsInclusive"],
                               "materialFamily":material["family"],
                               "textureChannels":[x["channel"] for x in material["channels"]]})
        dump(out/"priorities.json",{"scope":"Estimated receiving surfaces, not causal attribution",
             "materialAuditSha256":sha(audit),"levelSha256":sha(level),"objects":priorities,
             "background":load(out/"analysis/results.json")["background"],
             "boundaryDefinition":"A differing projected object label within the 3 by 3 pixel neighborhood"})
        report["success"]=True
    except Exception as error:
        report["success"]=False
        report["error"]=repr(error)
    report["finished"]=datetime.now().astimezone().isoformat()
    dump(out/"run.json",report)
    files=list(HERE.glob("*"))+list(out.rglob("*"))+list((ROOT/"Out/FirstLevelSurfaceAttributionR32-20261221-02").glob("*"))
    files=[p for p in files if p.is_file() and p!=out/"manifest.json"]
    dump(out/"manifest.json",{"scope":report["scope"],"files":{p.relative_to(ROOT).as_posix():sha(p) for p in sorted(set(files))}})
    print(json.dumps(report,indent=2))
    return 0 if report["success"] else 1

if __name__=="__main__":
    raise SystemExit(main())
