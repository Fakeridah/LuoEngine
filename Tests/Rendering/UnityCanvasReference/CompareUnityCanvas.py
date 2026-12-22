"""Compare fixed Unity UI captures to the native renderer, with an unsliced control."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "Tests/Rendering/Capture"))
from CompareCaptures import read_rgb, write_rgb

SIZES = ((800, 600), (960, 540), (900, 900))


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def compare(reference, candidate, width, height):
    delta = bytes(abs(a-b) for a,b in zip(reference, candidate))
    errors = [max(delta[i:i+3]) for i in range(0, len(delta), 3)]
    points = [i for i, e in enumerate(errors) if e > 8]
    bounds = None if not points else [min(i % width for i in points), min(i // width for i in points),
                                      max(i % width for i in points), max(i // width for i in points)]
    return {"meanAbsoluteRgbError": sum(delta)/len(delta), "maxChannelError": max(delta),
            "pixelsOver1": sum(e > 1 for e in errors), "pixelsOver8": len(points),
            "over8Bounds": bounds}, errors


def passes(m):
    return m["meanAbsoluteRgbError"] <= .03 and m["maxChannelError"] <= 16 and m["pixelsOver8"] <= 32


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--unity", type=Path, required=True)
    parser.add_argument("--native", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    result = []
    ok = True
    layouts = {"sample": (80,120,400,240), "dialogue": (54.9,489.1,688.6,100)}
    for layout, (x,y,rw,rh) in layouts.items():
        for w,h in SIZES:
            name = f"{layout}-{w}x{h}"
            unity_path = args.unity / f"{name}.png"
            sliced_path = args.native / f"{layout}-sliced-{w}x{h}.png"
            plain_path = args.native / f"{layout}-unsliced-{w}x{h}.png"
            info = json.loads((args.unity / f"{name}.json").read_text(encoding="utf-8-sig"))
            scale = min(w/800, h/600)
            left, top = (w-800*scale)/2+x*scale, (h-600*scale)/2+y*scale
            right, bottom = left+rw*scale, top+rh*scale
            expected = [left,h-bottom,left,h-top,right,h-top,right,h-bottom]
            if info["colorSpace"] != "Linear" or len(info["screenCorners"]) != 8 or max(abs(a-b) for a,b in zip(info["screenCorners"],expected)) > .01:
                raise ValueError(f"Unity geometry or color space mismatch at {name}")
            reference = read_rgb(unity_path,w,h)
            sliced = read_rgb(sliced_path,w,h)
            plain = read_rgb(plain_path,w,h)
            metrics, errors = compare(reference,sliced,w,h)
            control, _ = compare(reference,plain,w,h)
            control_detected = not passes(control)
            ok &= passes(metrics) and control_detected
            heat = bytearray(w*h*3)
            for i,e in enumerate(errors):
                heat[i*3] = min(255,e*16)
            write_rgb(args.output / f"diff-{name}.png",w,h,heat)
            result.append({"layout":layout,"viewport":[w,h], "unitySha256":sha(unity_path),
                           "nativeSha256":sha(sliced_path),"unslicedSha256":sha(plain_path),
                           "sliced":metrics,"unsliced":control,
                           "slicedPassed":passes(metrics),"unslicedDetected":control_detected})
            print(name,metrics,"unsliced detected",control_detected)
    (args.output / "comparison.json").write_text(json.dumps({"passed":bool(ok),"results":result},indent=2)+"\n",encoding="utf-8")
    return 0 if ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
