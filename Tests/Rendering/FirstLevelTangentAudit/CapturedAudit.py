"""Compare the shader frame with actual Unity built-in vertex tangents."""
import argparse
import json
import math
from pathlib import Path
import Audit as A

CAPTURE = A.ROOT / "Out/FirstLevelTangentUnitySandbox-20261221-01/tangent-capture.json"
CAPTURE_SHA = "5D21DAC7CA609769D8B96E000E13A5F6274A093FD185CB7822A610BAE32131E5"
URP = Path("Library/PackageCache/com.unity.render-pipelines.universal@66a8e36658da/ShaderLibrary/ShaderVariablesFunctions.hlsl")
CORE = Path("Library/PackageCache/com.unity.render-pipelines.core@74b1c5924895/ShaderLibrary/SpaceTransforms.hlsl")
UNITY_SOURCES = {
    URP: "EE5A335CB2AA0A111F73F62671A1E974303F4084EAD924833A91CD6DB63E7865",
    CORE: "BD0C174C2300EEC9BAF99BDDC5B003E34082766950D86E8D3746DF7E8693ACFA",
}


def compare(vertices, q, scale):
    p = [tuple(v["position"][a] for a in "xyz") for v in vertices]
    uv = [tuple(v["uv"][a] for a in "xy") for v in vertices]
    transform = lambda v: A.rotate(q, tuple(x*s for x, s in zip(v, scale)))
    t, b = A.derivatives(transform(A.sub(p[1], p[0])), transform(A.sub(p[2], p[0])),
                         (uv[1][0]-uv[0][0], uv[0][1]-uv[1][1]),
                         (uv[2][0]-uv[0][0], uv[0][1]-uv[2][1]))
    errors = [0.0] * 4
    for vertex in vertices:
        normal = tuple(vertex["normal"][a] for a in "xyz")
        n = A.unit(A.rotate(q, tuple(x/s for x, s in zip(normal, scale))))
        tangent = tuple(vertex["tangent"][a] for a in "xyz")
        sign = vertex["tangent"]["w"]
        if abs(abs(sign)-1) > 1e-5:
            raise ValueError("Invalid tangent handedness")
        world_t = A.unit(transform(tangent))
        world_b = A.mul(A.cross(n, world_t), sign * (-1 if math.prod(scale) < 0 else 1))
        production = A.frame(n, t, b)
        reference = world_t, world_b, n
        for i, (expected, actual) in enumerate(zip(reference, (production[0], A.mul(production[1], -1), production[2]))):
            errors[i] = max(errors[i], math.dist(expected, actual))
        sample = (0.3, 0.4, math.sqrt(0.75))
        errors[3] = max(errors[3], math.dist(A.mapped(reference, sample),
                         A.mapped(production, (sample[0], -sample[1], sample[2]))))
    return errors


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity-root", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    if A.sha(CAPTURE) != CAPTURE_SHA:
        raise ValueError("Unity tangent capture changed")
    source = Path(str(A.STAGE) + ".sources.json")
    if A.sha(source) != A.SOURCE_SHA:
        raise ValueError("Frozen source manifest changed")
    files = A.load(source)["files"]
    level = A.STAGE / "Games/LUO/Levels/FirstLevel.json"
    if A.sha(level).lower() != files["Games/LUO/Levels/FirstLevel.json"].lower():
        raise ValueError("Frozen level changed")
    for path, digest in UNITY_SOURCES.items():
        if A.sha(args.unity_root / path) != digest:
            raise ValueError("Unity shader source changed: " + str(path))
    A.verify_generated_geometry()
    capture = A.load(CAPTURE)
    if capture["unityVersion"] != "6000.6.8f1":
        raise ValueError("Unexpected Unity version")
    meshes = {}
    for mesh in capture["meshes"]:
        kind = mesh["name"]
        name, digest = A.CAPTURES[kind]
        path = A.ROOT / "Tests/Rendering/UnityReference" / name
        if A.sha(path) != digest:
            raise ValueError("Original mesh capture changed")
        original = A.load(path)
        original = original["primitives"][0] if kind == "cube" else original
        if (mesh["indices"] != original["indices"] or len(mesh["vertices"]) != len(original["vertices"])
            or any(v[k] != w[k] for v, w in zip(mesh["vertices"], original["vertices"])
                   for k in ("position", "normal", "uv"))):
            raise ValueError("Captured geometry differs from frozen mesh: " + kind)
        meshes[kind] = mesh
    results = []
    for obj in A.load(level)["objects"]:
        mesh = meshes[obj["mesh"]]
        q = tuple(obj["rotation"][a] for a in "xyzw")
        scale = tuple(obj["scale"][a] for a in "xyz")
        if any(abs(s) < 1e-12 for s in scale):
            raise ValueError("Singular scale")
        ix = mesh["indices"]
        errors = [compare([mesh["vertices"][i] for i in ix[j:j+3]], q, scale)
                  for j in range(0, len(ix), 3)]
        results.append({"name": obj["name"], "triangles": len(errors),
                        "maxTangentDistance": max(e[0] for e in errors),
                        "maxBitangentDistanceAfterYFlip": max(e[1] for e in errors),
                        "maxNormalDistance": max(e[2] for e in errors),
                        "maxMappedNormalDistanceAfterYFlip": max(e[3] for e in errors)})
    report = {"scope": "Actual Unity built-in vertex tangents versus geometric shader model",
              "captureSha256": CAPTURE_SHA, "sourceManifestSha256": A.SOURCE_SHA,
              "unitySourceSha256": {p.as_posix(): h for p, h in UNITY_SOURCES.items()},
              "objects": results,
              "limitations": ["Vertex comparison on flat triangles, front faces only.",
                              "No GPU interpolation, actual texture decoding, filtering or rasterization tested.",
                              "This does not establish the cause of the image residuals."]}
    with args.output.open("x", encoding="utf-8") as out:
        json.dump(report, out, indent=2, ensure_ascii=False)
        out.write("\n")
    print("Compared", len(results), "objects,", sum(r["triangles"] for r in results), "triangles")
    print("Maximum mapped normal distance", max(r["maxMappedNormalDistanceAfterYFlip"] for r in results))


if __name__ == "__main__":
    main()
