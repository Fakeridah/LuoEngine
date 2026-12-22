"""Fit shader-friendly quadratic RGB coefficients to Unity ambient probe samples."""
import argparse
import json
import math
from pathlib import Path

BASIS = ("x", "y", "z", "1", "xy", "yz", "zz", "zx", "xx-yy")


def basis(direction):
    x, y, z = (float(direction[k]) for k in "xyz")
    if not all(math.isfinite(v) for v in (x, y, z)) or abs(x*x + y*y + z*z - 1) > .0001:
        raise ValueError("Probe directions must be finite unit vectors")
    return (x, y, z, 1, x*y, y*z, z*z, z*x, x*x-y*y)


def solve(matrix, values):
    n = len(values)
    a = [list(row) + [v] for row, v in zip(matrix, values)]
    for i in range(n):
        pivot = max(range(i, n), key=lambda k: abs(a[k][i]))
        if abs(a[pivot][i]) < 1e-10:
            raise ValueError("Probe directions do not span the quadratic basis")
        a[i], a[pivot] = a[pivot], a[i]
        divisor = a[i][i]
        a[i] = [v / divisor for v in a[i]]
        for j in range(n):
            if j != i:
                factor = a[j][i]
                a[j] = [v - factor*w for v, w in zip(a[j], a[i])]
    return [a[i][-1] for i in range(n)]


def fit(samples):
    if len(samples) < 9:
        raise ValueError("At least nine independent probe samples are required")
    rows = [(basis(s["direction"]), tuple(float(s["value"][c]) for c in "rgb")) for s in samples]
    if not all(math.isfinite(v) for _, color in rows for v in color):
        raise ValueError("Non-finite probe sample")
    matrix = [[sum(b[i]*b[j] for b, _ in rows) for j in range(9)] for i in range(9)]
    channels = [solve(matrix, [sum(b[i]*v[c] for b, v in rows) for i in range(9)]) for c in range(3)]
    residual = max(abs(sum(x*y for x, y in zip(b, channels[c])) - v[c])
                   for b, v in rows for c in range(3))
    return [dict(zip("xyz", (channels[c][i] for c in range(3)))) for i in range(9)], residual


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("source", type=Path, help="Unity environment.json or sky provenance JSON")
    p.add_argument("output", type=Path, help="New ambient probe JSON")
    args = p.parse_args()
    metadata = json.loads(args.source.read_text(encoding="utf-8-sig"))
    metadata = metadata.get("unityCapture", metadata)
    coefficients, residual = fit(metadata["ambientSamples"])
    if residual > .0001:
        p.error(f"Probe fit residual is too high: {residual}")
    result = {
        "formatVersion": 1, "scene": metadata["scene"], "unitySceneSha256": metadata["unitySceneSha256"],
        "basis": BASIS, "units": "linear RGB, evaluated for a unit world-space normal",
        "sampleCount": len(metadata["ambientSamples"]), "maxSampleResidual": residual,
        "coefficients": coefficients
    }
    with args.output.open("x", encoding="utf-8", newline="\n") as stream:
        json.dump(result, stream, indent=2, allow_nan=False)
        stream.write("\n")


if __name__ == "__main__":
    main()