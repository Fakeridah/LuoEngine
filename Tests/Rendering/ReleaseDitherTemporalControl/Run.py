"""Exercise only synthetic rendering through a pinned published package."""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import sys

ROOT=Path(__file__).resolve().parents[3]
HERE=Path(__file__).resolve().parent

def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output",type=Path)
    parser.add_argument("--package",type=Path,required=True)
    parser.add_argument("--package-sha",required=True)
    parser.add_argument("--source-sha",required=True)
    a=parser.parse_args()
    out=a.output.resolve(); out.relative_to(ROOT/"Out")
    package=a.package.resolve()
    manifest=package/"package-manifest.json"
    def verify():
        if digest(manifest)!=a.package_sha.upper():
            raise ValueError("Package manifest changed")
        data=json.loads(manifest.read_text(encoding="utf-8-sig"))
        if data["sourceSnapshotManifestSha256"].upper()!=a.source_sha.upper():
            raise ValueError("Unexpected source snapshot")
        for item in data["files"]:
            path=(package/item["path"]).resolve()
            path.relative_to(package)
            if digest(path)!=item["sha256"].upper():
                raise ValueError("Package integrity failed")
        return len(data["files"])
    def sources():
        return {p.relative_to(ROOT).as_posix():digest(p) for p in sorted(HERE.rglob("*"))
                if p.is_file() and "__pycache__" not in p.parts}
    count=verify(); before=sources()
    out.mkdir(parents=True,exist_ok=False)
    report={"passed":False,"packageSha256":a.package_sha.upper(),"sourceSha256":a.source_sha.upper(),
            "verifiedPackageFiles":count,"inputs":before,"steps":[]}
    def run(label,command):
        with (out/(label+".log")).open("wb") as log:
            p=subprocess.run([str(x) for x in command],cwd=ROOT,stdout=log,stderr=subprocess.STDOUT)
        report["steps"].append({"name":label,"exitCode":p.returncode})
        if p.returncode: raise RuntimeError(label+" failed")
    try:
        run("build",["dotnet","build",HERE/"Luo.Rendering.ReleaseDitherTemporalControl.csproj","-c","Release",
                     "-p:PackageRoot="+str(package),"--artifacts-path",out/"obj","-o",out/"bin"])
        for name in ("Luo.Engine.dll","Luo.Rendering.dll"):
            if digest(out/"bin"/name)!=digest(package/name):
                raise ValueError("Published managed library mismatch")
        run("gpu",["dotnet",out/"bin/Luo.Rendering.ReleaseDitherTemporalControl.dll",package,out/"capture"])
        report["passed"]=True
    except Exception as error:
        report["error"]=repr(error)
    finally:
        try:
            verify()
            if sources()!=before: raise ValueError("Test inputs changed")
        except Exception as error:
            report["passed"]=False; report["verificationError"]=repr(error)
        (out/"run.json").write_text(json.dumps(report,indent=2)+"\n",encoding="utf-8")
    print(json.dumps({k:report[k] for k in ("passed","verifiedPackageFiles","steps")}))
    return 0 if report["passed"] else 1

if __name__=="__main__":
    sys.exit(main())
