"""Check the six fixed host views against the archived pre-deferred baseline."""
from pathlib import Path
import argparse, hashlib, json, sys
ROOT=Path(__file__).resolve().parents[3]
HERE=Path(__file__).resolve().parent
EVIDENCE=HERE/"Evidence-2026-12-20-r01"
REFERENCE=ROOT/"Tests/Rendering/Captures/RenderHostProposed-2026-12-20-r01/host"
sys.path.insert(0,str(ROOT/"Tests/Rendering/Capture"))
from CompareCaptures import read_rgb
NAMES=[f"Test_{s}-{v}.png" for s in "ABC" for v in ("spawn","detail")]
def sha(p): return hashlib.sha256(p.read_bytes()).hexdigest()
def compare(directory):
    results=[]
    for name in NAMES:
        a=read_rgb(directory/name,960,540); b=read_rgb(REFERENCE/name,960,540)
        diff=[max(abs(a[i+j]-b[i+j]) for j in range(3)) for i in range(0,len(a),3)]
        results.append(dict(name=name,maxChannelError=max(diff),pixelsOver1=sum(d>1 for d in diff),
                            candidateSha256=sha(directory/name),referenceSha256=sha(REFERENCE/name)))
    return results
def main():
    p=argparse.ArgumentParser()
    p.add_argument("--candidate-dir",type=Path)
    p.add_argument("--check-current",action="store_true")
    a=p.parse_args()
    if a.candidate_dir:
        results=compare(a.candidate_dir)
        print(json.dumps(results,indent=2))
        return 1 if any(r["pixelsOver1"] for r in results) else 0
    manifest=json.loads((EVIDENCE/"manifest.json").read_text(encoding="utf-8-sig"))
    for name,digest in manifest["files"].items():
        if sha(EVIDENCE/name)!=digest: raise ValueError("Evidence changed: "+name)
    if compare(EVIDENCE/"images")!=manifest["results"] or any(r["pixelsOver1"] for r in manifest["results"]):
        raise ValueError("Image comparison failed")
    run=json.loads((EVIDENCE/"run.json").read_text(encoding="utf-8-sig"))
    if sha(EVIDENCE/"source-manifest.json")!=run["sourceManifestSha256"]:
        raise ValueError("Source manifest mismatch")
    sources=json.loads((EVIDENCE/"source-manifest.json").read_text(encoding="utf-8-sig"))["files"]
    for name,digest in manifest["currentInputs"].items():
        if sources.get(name)!=digest: raise ValueError("Source mismatch: "+name)
        if a.check_current and sha(ROOT/name)!=digest: raise ValueError("Current input changed: "+name)
    print("Deferred scene evidence verified.")
    return 0
if __name__=="__main__":
    sys.exit(main())
