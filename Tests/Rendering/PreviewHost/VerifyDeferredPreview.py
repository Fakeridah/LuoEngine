"""Compare archived deferred preview images against the earlier renderer baselines."""
from pathlib import Path
import hashlib,json,sys
ROOT=Path(__file__).resolve().parents[3]
EV=Path(__file__).resolve().parent/"Evidence-2026-12-20-r01"
sys.path.insert(0,str(ROOT/"Tests/Rendering/Capture"))
from CompareCaptures import read_rgb

def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def read(p):return json.loads(p.read_text(encoding="utf-8-sig"))
def main():
    folder=EV/"deferred"; metrics=read(folder/"synthetic-metrics.json")
    if len(metrics)!=13:raise ValueError("Missing deferred cases")
    for name,row in metrics.items():
        a=read_rgb(folder/"synthetic"/(name+".png"),480,360)
        b=read_rgb(folder/"synthetic-reference"/(name+".png"),480,360)
        delta=[abs(x-y) for x,y in zip(a,b)]
        actual={"mae":sum(delta)/len(delta),"max":max(delta),
            "pixelsOver8":sum(max(delta[i:i+3])>8 for i in range(0,len(delta),3))}
        if actual!=row or actual["mae"]>.05 or actual["max"]>4 or actual["pixelsOver8"]:
            raise ValueError("Synthetic mismatch: "+name)
    rows=read(folder/"host-metrics.json")
    if len(rows)!=6:raise ValueError("Missing scene views")
    for row in rows:
        a=folder/"host"/row["name"];b=folder/"host-reference"/row["name"]
        if sha(a)!=row["candidateSha256"] or sha(b)!=row["referenceSha256"]:raise ValueError("Host hash mismatch")
        x=read_rgb(a,960,540);y=read_rgb(b,960,540)
        delta=[max(abs(x[i+j]-y[i+j]) for j in range(3)) for i in range(0,len(x),3)]
        if max(delta)!=row["maxChannelError"] or sum(v>1 for v in delta)!=row["pixelsOver1"] or row["pixelsOver1"]:
            raise ValueError("Host metric mismatch: "+row["name"])
    print("Deferred preview verified: 13 synthetic cases and 6 scene views.")
if __name__=="__main__":main()
