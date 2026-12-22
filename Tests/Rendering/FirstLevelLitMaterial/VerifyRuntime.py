"""Verify the isolated Unity color probe against the recorded material source."""
import argparse
import hashlib
import json
from pathlib import Path

HERE=Path(__file__).resolve().parent
EVIDENCE=HERE/"Evidence-2026-12-20-r01"
SOURCE_FILES=("SourceAudit.json","VerifySource.py","VerifyRuntime.py","UnityLitProbe.cs.template",
              "ReadBaseColor.shader","RunUnityLitProbe.ps1")


def sha(p):
    return hashlib.sha256(p.read_bytes()).hexdigest()


def load(p):
    return json.loads(p.read_text(encoding="utf-8-sig"))


def linear(v):
    return v/12.92 if v<=.04045 else ((v+.055)/1.055)**2.4


def main():
    parser=argparse.ArgumentParser()
    parser.add_argument("--check-current",action="store_true")
    args=parser.parse_args()
    manifest=load(EVIDENCE/"manifest.json")
    for name,expected in manifest["files"].items():
        if sha(EVIDENCE/name)!=expected: raise ValueError("Evidence mismatch: "+name)
    if args.check_current:
        for name,expected in manifest["sources"].items():
            if sha(HERE/name)!=expected: raise ValueError("Source mismatch: "+name)
    source=load(HERE/"SourceAudit.json")
    runtime=load(EVIDENCE/"result.json")
    if runtime["guid"]!=source["guid"] or runtime["localId"]!=source["localId"] or runtime["packageVersion"]!=source["lockedVersion"]:
        raise ValueError("Material identity mismatch.")
    if runtime["materialColor"]!=source["serializedColors"]["_BaseColor"] or runtime["colorSpace"]!="Linear":
        raise ValueError("Material color mismatch.")
    c=runtime["materialColor"]
    expected=[linear(v) for v in c[:3]]+[c[3]]
    if max(abs(a-b) for a,b in zip(expected,runtime["gpuColor"]))>1e-6:
        raise ValueError("Unexpected GPU color conversion.")
    if manifest["probeMaterialSha256"]!=source["materialSha256"]:
        raise ValueError("Probe material source mismatch.")
    print("Unity Lit color probe verified.")
    return 0


if __name__=="__main__":
    raise SystemExit(main())
