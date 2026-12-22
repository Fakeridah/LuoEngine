"""Analyze the saved failure images without running the stopped GPU probe."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "Tests/Rendering/Capture"))
from CompareCaptures import read_rgb

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("capture", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    files = {key: args.capture / ("test.coordinate.checkpoint-frame0-" + key + ".png")
             for key in ("actual", "fresh", "reset")}
    images = {key: read_rgb(path, 640, 360) for key, path in files.items()}
    def difference(a, b):
        x, y = images[a], images[b]
        values = [max(abs(x[i+j]-y[i+j]) for j in range(3)) for i in range(0,len(x),3)]
        return dict(max=max(values), differentPixels=sum(v>0 for v in values),
                    over1=sum(v>1 for v in values), over8=sum(v>8 for v in values),
                    meanMax=sum(values)/len(values))
    result = dict(scope="Offline comparison of archived frame-zero captures", dimensions=[640,360],
        comparisons={a+"-vs-"+b:difference(a,b) for a,b in
                     (("actual","fresh"),("reset","fresh"),("actual","reset"))},
        sha256={key:hashlib.sha256(path.read_bytes()).hexdigest().upper() for key,path in files.items()},
        interpretation="Explicit reset also differs from a fresh renderer; exact equality alone cannot establish stale history.")
    with args.output.open("x", encoding="utf-8") as out:
        json.dump(result, out, indent=2)
        out.write("\n")
    print(json.dumps(result, indent=2))

if __name__ == "__main__":
    main()
