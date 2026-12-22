"""Confirm the GPU Distort source comparison detects regressions."""
import argparse
import json
from pathlib import Path
import shutil
import subprocess
import sys

MUTATIONS={
    "scale":("uv=uv/1.1+.05;","uv=uv/1.5+.05;"),
    "time":("float t=SurfaceTime*.8,","float t=0,"),
    "alpha":("return SurfaceSample(uv);","return float4(SurfaceSample(uv).rgb,1);"),
}

def main():
    p=argparse.ArgumentParser()
    for name in ("source","shaders","exe","capture","output"):
        p.add_argument("--"+name,type=Path,required=True)
    a=p.parse_args()
    source,shaders,exe,capture,out=(getattr(a,n).resolve() for n in ("source","shaders","exe","capture","output"))
    out.mkdir(parents=True,exist_ok=False)
    results=[]
    for name,(before,after) in MUTATIONS.items():
        folder=out/name
        mutant=folder/"shaders"
        mutant.mkdir(parents=True)
        for shader in shaders.glob("*.hlsl"): shutil.copy2(shader,mutant/shader.name)
        file=mutant/"SurfaceEffects.hlsl"
        text=file.read_text(encoding="utf-8")
        if text.count(before)!=1: raise ValueError("Mutation source changed: "+name)
        file.write_text(text.replace(before,after),encoding="utf-8")
        run=subprocess.run([sys.executable,"-B",str(Path(__file__).with_name("CompareSource.py")),
            "--source",str(source),"--shaders",str(mutant),"--exe",str(exe),"--capture",str(capture),
            "--output",str(folder/"comparison")],capture_output=True,text=True,errors="replace")
        report=folder/"comparison"/"results.json"
        data=json.loads(report.read_text(encoding="utf-8")) if report.exists() else {}
        detected=run.returncode==1 and any(c["meanRgbByte"]>data["maxMeanRgbByte"] for c in data.get("cases",[]))
        results.append(dict(name=name,exitCode=run.returncode,detected=detected))
        if not detected: print(run.stderr,run.stdout[-1000:])
    (out/"results.json").write_text(json.dumps(results,indent=2),encoding="utf-8")
    print(json.dumps(results,indent=2))
    return 0 if all(r["detected"] for r in results) else 1

if __name__=="__main__":
    raise SystemExit(main())
