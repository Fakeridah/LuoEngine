"""Check the environment mip mapping against the pinned Unity Core formulas."""

import argparse
import hashlib
import json
import math
from pathlib import Path
import struct
import sys

ROOT = Path(__file__).resolve().parents[3]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def f32(value):
    return struct.unpack("f", struct.pack("f", value))[0]


def forward(p):
    return f32(f32(p * f32(f32(1.7) - f32(f32(0.7) * p))) * 6)


def shader_inverse(q):
    discriminant = max(0, f32(f32(2.89) - f32(f32(2.8) * q)))
    return f32(f32(f32(1.7) - f32(math.sqrt(discriminant))) / f32(1.4))


def unity_inverse(q):
    value = f32(f32(1.7 / 1.4) - f32(math.sqrt(max(0, f32(f32(2.89 / 1.96) - f32(f32(2.8 / 1.96) * q))))))
    return min(1, max(0, value))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--registration", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    registration = json.loads(args.registration.read_text(encoding="utf-8-sig"))
    report = {"completed": False, "registrationSha256": sha(args.registration), "toolSha256": sha(Path(__file__))}
    try:
        for name, expected in registration["inputs"].items():
            path = Path(name)
            if not path.is_absolute():
                path = ROOT / path
            if sha(path) != expected:
                raise ValueError("Input changed: " + name)
        lit = (ROOT / "Engine/Shaders/Lit.hlsl").read_text(encoding="utf-8")
        env = (ROOT / "Engine/Shaders/Environment.hlsl").read_text(encoding="utf-8")
        native = (ROOT / "Engine/Native/src/renderer.cpp").read_text(encoding="utf-8")
        unity_path = next(Path(n) for n in registration["inputs"] if n.endswith("ImageBasedLighting.hlsl"))
        unity = unity_path.read_text(encoding="utf-8")
        anchors = ((lit, "perceptualRoughness*(1.7-.7*perceptualRoughness)*6"),
                   (env, "(1.7-sqrt(max(0,2.89-2.8*Roughness)))/1.4"),
                   (env, "float a = perceptual*perceptual, a2 = a*a;"),
                   (native, "EnvironmentMips = 7"),
                   (native, "float(i)/float(EnvironmentMips-1)"),
                   (unity, "perceptualRoughness * (1.7 - 0.7 * perceptualRoughness)"),
                   (unity, "1.7 / 1.4 - sqrt(2.89 / 1.96 - (2.8 / 1.96) * perceptualRoughness)"),
                   (unity, "#define UNITY_SPECCUBE_LOD_STEPS 6"))
        if any(anchor not in source for source, anchor in anchors):
            raise ValueError("Mapping source anchor changed")
        previous = -1
        max_roundtrip = max_unity = 0
        for i in range(4097):
            p = f32(i / 4096)
            lod = forward(p)
            q = f32(lod / 6)
            inverse = shader_inverse(q)
            max_roundtrip = max(max_roundtrip, abs(inverse - p))
            max_unity = max(max_unity, abs(inverse - unity_inverse(q)))
            if not math.isfinite(inverse) or lod <= previous or not 0 <= lod <= 6:
                raise ValueError("Invalid or nonmonotonic LOD")
            previous = lod
        levels = []
        for i in range(7):
            q = f32(i / 6)
            p = shader_inverse(q) if i else 0
            lod = forward(p)
            if abs(lod - i) > 0.00001:
                raise ValueError("Mip round trip failed")
            levels.append({"mip": i, "perceptualRoughness": p, "ggxRoughness": p * p, "roundTripLod": lod})
        if max_roundtrip > 0.00001 or max_unity > 0.00001:
            raise ValueError("Mapping precision exceeded tolerance")
        report.update(completed=True, samples=4097, maxRoundTripError=max_roundtrip,
                      maxUnityInverseDifference=max_unity, levels=levels)
    except Exception as error:
        report["error"] = repr(error)
    with args.output.open("x", encoding="utf-8") as stream:
        json.dump(report, stream, indent=2)
        stream.write("\n")
    print(json.dumps({k: report.get(k) for k in ("completed", "error", "maxRoundTripError", "maxUnityInverseDifference")}))
    return 0 if report["completed"] else 1


if __name__ == "__main__":
    sys.exit(main())
