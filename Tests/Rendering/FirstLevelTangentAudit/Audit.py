"""Compare geometric tangent frames using the frozen first-level inputs."""
import argparse
import hashlib
import importlib.util
import json
import math
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
STAGE = ROOT / "Out/PublishSource-70fdc91a9b874b2da71972aad9c71153-stage"
SOURCE_SHA = "4A0A0814BBC5BEC9C5B79E6FC3929089D6EF73D8F75FA92C378B3012F64E3F8F"
CAPTURES = {
    "cube": ("UnityBuiltInPrimitives.json", "BAE2DBBC058E83930F9FE08F485F093D4FB804C1AC9D6379D7D4C9AD072750D1"),
    "plane": ("UnityBuiltInPlane.json", "9DA39A51D95E99BE85042C45F2F4E8B1BBB18A331711DA5E1C0051555C514261"),
}


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def verify_generated_geometry():
    reference = ROOT / "Tests/Rendering/UnityReference"
    for generator, capture, generated in (
        ("GenerateUnityPrimitives.py", "UnityBuiltInPrimitives.json", "UnityPrimitiveGeometry.cs"),
        ("GenerateUnityPlane.py", "UnityBuiltInPlane.json", "UnityPlaneGeometry.cs"),
    ):
        spec = importlib.util.spec_from_file_location("geometry_generator", reference / generator)
        module = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(module)
        actual = (STAGE / "Engine/Managed/Luo.Rendering" / generated).read_bytes()
        if module.generate((reference / capture).read_bytes()) != actual:
            raise ValueError("Generated geometry differs: " + generated)


def add(a, b):
    return tuple(x + y for x, y in zip(a, b))


def sub(a, b):
    return tuple(x - y for x, y in zip(a, b))


def mul(a, s):
    return tuple(x * s for x in a)


def dot(a, b):
    return sum(x * y for x, y in zip(a, b))


def cross(a, b):
    return (a[1]*b[2]-a[2]*b[1], a[2]*b[0]-a[0]*b[2], a[0]*b[1]-a[1]*b[0])


def unit(v):
    length = math.sqrt(dot(v, v))
    if length < 1e-12:
        raise ValueError("Degenerate vector")
    return mul(v, 1 / length)


def rotate(q, v):
    x, y, z, w = unit(q)
    t = mul(cross((x, y, z), v), 2)
    return add(v, add(mul(t, w), cross((x, y, z), t)))


def derivatives(e1, e2, uv1, uv2):
    determinant = uv1[0]*uv2[1] - uv1[1]*uv2[0]
    if abs(determinant) < 1e-12:
        raise ValueError("Degenerate UV triangle")
    return (mul(sub(mul(e1, uv2[1]), mul(e2, uv1[1])), 1/determinant),
            mul(sub(mul(e2, uv1[0]), mul(e1, uv2[0])), 1/determinant))


def frame(n, t, b):
    n = unit(n)
    t = unit(sub(t, mul(n, dot(n, t))))
    sign = -1 if dot(cross(n, t), b) < 0 else 1
    return t, mul(cross(n, t), sign), n


def mapped(basis, sample):
    return unit(add(add(mul(basis[0], sample[0]), mul(basis[1], sample[1])),
                    mul(basis[2], sample[2])))


def object_frame(n, t, b, q, scale):
    # URP transforms the supplied tangent and uses its handedness and scale sign.
    local_n = unit(n)
    local_t = unit(sub(t, mul(local_n, dot(local_n, t))))
    sign = -1 if dot(cross(local_n, local_t), b) < 0 else 1
    if math.prod(scale) < 0:
        sign *= -1
    world_n = unit(rotate(q, tuple(x/s for x, s in zip(local_n, scale))))
    world_t = unit(rotate(q, tuple(x*s for x, s in zip(local_t, scale))))
    return world_t, mul(cross(world_n, world_t), sign), world_n


def compare_triangle(vertices, q, scale):
    p = [tuple(v["position"][a] for a in "xyz") for v in vertices]
    normals = [tuple(v["normal"][a] for a in "xyz") for v in vertices]
    if any(math.dist(normals[0], n) > 1e-5 for n in normals[1:]):
        raise ValueError("This audit requires flat triangle normals")
    uv = [tuple(v["uv"][a] for a in "xy") for v in vertices]
    e1, e2 = sub(p[1], p[0]), sub(p[2], p[0])
    d1, d2 = sub(uv[1], uv[0]), sub(uv[2], uv[0])
    t, b = derivatives(e1, e2, d1, d2)
    reference = object_frame(normals[0], t, b, q, scale)
    transform = lambda v: rotate(q, tuple(x*s for x, s in zip(v, scale)))
    # The production mesh flips V before the shader takes UV derivatives.
    t, b = derivatives(transform(e1), transform(e2), (d1[0], -d1[1]), (d2[0], -d2[1]))
    n = rotate(q, tuple(x/s for x, s in zip(normals[0], scale)))
    production = frame(n, t, b)
    sample = (0.3, 0.4, math.sqrt(0.75))
    expected = mapped(reference, sample)
    with_flip = mapped(production, (sample[0], -sample[1], sample[2]))
    without_flip = mapped(production, sample)
    return (math.dist(expected, with_flip), math.dist(expected, without_flip))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    source = Path(str(STAGE) + ".sources.json")
    if sha(source) != SOURCE_SHA:
        raise ValueError("Source manifest changed")
    files = load(source)["files"]
    inputs = {}
    for name in ("Games/LUO/Levels/FirstLevel.json", "Engine/Shaders/Lit.hlsl",
                 "Engine/Managed/Luo.Rendering/UnityPrimitiveGeometry.cs",
                 "Engine/Managed/Luo.Rendering/UnityPlaneGeometry.cs"):
        path = STAGE / name
        if sha(path).lower() != files[name].lower():
            raise ValueError("Frozen source changed: " + name)
        inputs[name] = sha(path)
    verify_generated_geometry()
    shader = (STAGE / "Engine/Shaders/Lit.hlsl").read_text(encoding="utf-8-sig")
    for expression in ("ddx(input.worldPosition)", "ddy(input.uv)",
                       "(dp1 * dt2.y - dp2 * dt1.y) / determinant",
                       "(dp2 * dt1.x - dp1 * dt2.x) / determinant",
                       "bitangent = cross(n, tangent) * sign",
                       "sampleNormal.xy *= NormalStrength"):
        if expression not in shader:
            raise ValueError("Shader expression changed: " + expression)
    meshes = {}
    for kind, (name, digest) in CAPTURES.items():
        path = ROOT / "Tests/Rendering/UnityReference" / name
        if sha(path) != digest:
            raise ValueError("Mesh capture changed: " + name)
        data = load(path)
        meshes[kind] = data["primitives"][0] if kind == "cube" else data
        if meshes[kind].get("name", kind) != kind:
            raise ValueError("Unexpected primitive")
        inputs[name] = digest
    results = []
    for obj in load(STAGE / "Games/LUO/Levels/FirstLevel.json")["objects"]:
        mesh = meshes[obj["mesh"]]
        q = tuple(obj["rotation"][a] for a in "xyzw")
        scale = tuple(obj["scale"][a] for a in "xyz")
        if any(abs(s) < 1e-12 for s in scale):
            raise ValueError("Singular object scale")
        ix = mesh["indices"]
        errors = [compare_triangle([mesh["vertices"][i] for i in ix[j:j+3]], q, scale)
                  for j in range(0, len(ix), 3)]
        results.append({"name": obj["name"], "triangles": len(errors),
                        "maxNormalDistanceWithYFlip": max(e[0] for e in errors),
                        "maxNormalDistanceWithoutYFlip": max(e[1] for e in errors)})
    report = {"scope": "Geometric comparison of reconstructed frames on flat triangles",
              "sourceManifestSha256": SOURCE_SHA, "inputs": inputs, "objects": results,
              "generatedGeometryMatchesFrozenSource": True,
              "limitations": ["Unity vertex tangents were not captured. Reference tangents are derived from UV.",
                              "No GPU interpolation, texture encoding, rasterization or actual normal samples are tested.",
                              "Distances use a synthetic unit tangent-space normal and are not image errors."]}
    with args.output.open("x", encoding="utf-8") as out:
        json.dump(report, out, indent=2, ensure_ascii=False)
        out.write("\n")
    print("Compared", len(results), "objects,", sum(r["triangles"] for r in results), "triangles")
    print("Maximum distance with Y flip", max(r["maxNormalDistanceWithYFlip"] for r in results))


if __name__ == "__main__":
    main()
