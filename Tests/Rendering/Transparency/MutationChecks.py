"""Verify that the GPU regression detects three isolated shader errors."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess


def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("--shaders",required=True,type=Path)
    p.add_argument("--exe",required=True,type=Path,help="Built transparency test DLL")
    p.add_argument("--capture",required=True,type=Path)
    p.add_argument("--output",required=True,type=Path)
    args=p.parse_args()
    args.output.mkdir(parents=True,exist_ok=False)
    original=(args.shaders/"Lit.hlsl").read_text(encoding="utf-8")
    cases=[
        ("diffuse-alpha", "float diffuseAlpha = (MaterialFlags & PreserveTransparentSpecular) ? base.a : 1;",
         "float diffuseAlpha = 1;", "Zero-alpha diffuse leaked"),
        ("specular-alpha", "return (diffuse * diffuseAlpha + f0 * spec) * nl;",
         "return (diffuse * diffuseAlpha + f0 * spec * diffuseAlpha) * nl;", "Zero-alpha specular was lost"),
        ("flag", "static const uint PreserveTransparentSpecular = 64;",
         "static const uint PreserveTransparentSpecular = 128;", "Zero-alpha diffuse leaked"),
    ]
    report=[]
    for name,before,after,error in cases:
        if original.count(before)!=1: raise ValueError("Mutation source changed: "+name)
        folder=args.output/name
        shutil.copytree(args.shaders,folder)
        shader=folder/"Lit.hlsl"
        shader.write_text(original.replace(before,after),encoding="utf-8",newline="\n")
        result=subprocess.run(["dotnet",str(args.exe.resolve()),str(folder.resolve()),str(args.capture.resolve()),
                               str((args.output/(name+".json")).resolve())],capture_output=True,text=True)
        if result.returncode==0 or error not in result.stderr:
            raise RuntimeError(f"{name} did not fail as expected: {result.stdout} {result.stderr}")
        report.append({"mutation":name,"exitCode":result.returncode,"detected":error,
                       "shaderSha256":hashlib.sha256(shader.read_bytes()).hexdigest()})
    (args.output/"report.json").write_text(json.dumps(report,indent=2)+"\n",encoding="utf-8")
    print("Three transparent-specular shader mutations detected")


if __name__=="__main__":
    main()
