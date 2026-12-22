"""Compare production host captures to the verified six-image rendering baseline."""
from pathlib import Path
import argparse
import hashlib
import json
import sys

HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(HERE.parent/"Capture"))
from CompareCaptures import read_rgb

REFERENCE=HERE.parent/"Captures/RenderHostProposed-2026-12-20-r01/host"
NAMES=[f"Test_{scene}-{view}.png" for scene in "ABC" for view in ("spawn","detail")]
MAX_CHANNEL_ERROR=1

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("--capture",type=Path,required=True)
    p.add_argument("--reference",type=Path,default=REFERENCE)
    p.add_argument("--report",type=Path)
    args=p.parse_args()
    results=[]
    for name in NAMES:
        candidate=args.capture/name
        reference=args.reference/name
        a=read_rgb(candidate,960,540)
        b=read_rgb(reference,960,540)
        if a==b:
            maximum=over=0
        else:
            maximum=0
            over=0
            for i in range(0,len(a),3):
                difference=max(abs(a[i+j]-b[i+j]) for j in range(3))
                maximum=max(maximum,difference)
                if difference>MAX_CHANNEL_ERROR: over+=1
        results.append({"name":name,"candidateSha256":sha(candidate),"referenceSha256":sha(reference),
                        "maxChannelError":maximum,"pixelsOverTolerance":over})
    report={"width":960,"height":540,"maxAllowedChannelError":MAX_CHANNEL_ERROR,"results":results}
    if args.report:
        args.report.write_text(json.dumps(report,indent=2)+"\n",encoding="utf-8")
    for result in results:
        print(result["name"],"max channel error",result["maxChannelError"],"pixels over tolerance",result["pixelsOverTolerance"])
    return 1 if any(r["pixelsOverTolerance"] for r in results) else 0

if __name__=="__main__":
    try:
        sys.exit(main())
    except (OSError,ValueError,KeyError) as error:
        print(error,file=sys.stderr)
        sys.exit(1)
