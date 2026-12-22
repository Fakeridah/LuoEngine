"""Verify first-level layer and tag data and probe the candidate's Jolt queries."""
from pathlib import Path
import argparse, datetime, hashlib, json, os, subprocess, sys, uuid, xml.etree.ElementTree as ET, zlib

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "Games/LUO/Tools"))
import export_unity as unity

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()

def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--package", type=Path, required=True)
    parser.add_argument("--unity-root", type=Path, required=True)
    args = parser.parse_args()
    package, original = args.package.resolve(), args.unity_root.resolve()
    output = ROOT / "Out" / ("FirstLevelLayers-" + datetime.datetime.now().strftime("%Y%m%d-%H%M%S") + "-" + uuid.uuid4().hex[:8])
    output.mkdir(parents=True, exist_ok=False)
    steps, details = [], {}
    status, error = "failed", None

    def run(name, command, env=None):
        command = [str(part) for part in command]
        log = output / (name + ".log")
        with log.open("wb") as stream:
            code = subprocess.run(command, cwd=ROOT, env=env, stdout=stream,
                                  stderr=subprocess.STDOUT, timeout=180).returncode
        steps.append({"name": name, "exitCode": code, "sha256": sha(log), "command": command})
        if code:
            raise RuntimeError(name + " failed")

    def check_package():
        manifest = load(package / "package-manifest.json")
        for entry in manifest["files"]:
            path = (package / entry["path"]).resolve()
            if not path.is_relative_to(package) or path.stat().st_size != entry["bytes"] or sha(path) != entry["sha256"].upper():
                raise ValueError("Package file differs: " + entry["path"])
        return sha(package / "package-manifest.json")

    try:
        package_hash = check_package()
        scene = original / "Assets/_Recovery/0.unity"
        reference = load(ROOT / "Tests/FirstLevelAudit/reference.json")
        assert sha(scene) == reference["scene"]["sha256"].upper(), "Original scene changed"
        expected = unity.read_layer_tags(original)
        project = load(package / "Games/LUO/LUO.luoproject")
        assert project["layerTags"] == expected, "Project layer/tag settings differ"
        profile = load(package / "Games/LUO/Content/first-level-player-spawn.json")
        assert profile["movementLayer"] == int(next(k for k, v in expected["layers"].items() if v == "Player"))
        originals = {}
        for ident, (kind, block) in unity.parts(unity.read(scene)).items():
            if kind != 1:
                continue
            key = zlib.crc32(f"0:{ident}".encode()) or 1
            assert key not in originals, "Object ID collision"
            originals[key] = (int(unity.field(block, "m_Layer", "0")),
                              unity.string(unity.field(block, "m_TagString", "Untagged")))
        objects = load(package / "Games/LUO/Levels/FirstLevel.json")["objects"]
        for obj in objects:
            layer, tag = originals[obj["id"]]
            assert (obj["layer"], obj["tag"]) == (layer, tag) and obj["collider"]["layer"] == layer
            assert tag in expected["tags"] and 0 <= layer < 32
        details = {"objects": len(objects), "playerLayer": profile["movementLayer"],
                   "layers": sorted({o["layer"] for o in objects}), "tags": sorted({o["tag"] for o in objects}),
                   "matrixRows": len(expected["collisionMasks"]), "packageManifestSha256": package_hash,
                   "sceneSha256": sha(scene), "tagManagerSha256": sha(original / "ProjectSettings/TagManager.asset"),
                   "dynamicsManagerSha256": sha(original / "ProjectSettings/DynamicsManager.asset")}
        project_xml = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
        props = ET.SubElement(project_xml, "PropertyGroup")
        for key, value in {"OutputType": "Exe", "TargetFramework": "net8.0", "ImplicitUsings": "enable",
                           "Nullable": "enable", "EnableDefaultCompileItems": "false"}.items():
            ET.SubElement(props, key).text = value
        items = ET.SubElement(project_xml, "ItemGroup")
        ET.SubElement(items, "Compile", Include=str(Path(__file__).with_name("Program.cs")))
        for name in ("Luo.Engine", "Luo.Physics", "Luo.Runtime", "LUO.Game", "Luo.Audio", "Luo.Rendering"):
            ref = ET.SubElement(items, "Reference", Include=name)
            ET.SubElement(ref, "HintPath").text = str(package / (name + ".dll"))
        project_file = output / "Probe.csproj"
        ET.ElementTree(project_xml).write(project_file, encoding="utf-8", xml_declaration=True)
        run("build", ["dotnet", "build", project_file, "-c", "Release", "--nologo",
                      "--artifacts-path", output / "artifacts", "-o", output / "bin"])
        env = os.environ.copy()
        env["LUO_NATIVE_DIR"] = str(package)
        run("probe", [output / "bin/Probe.exe", package / "Games/LUO/LUO.luoproject", profile["movementLayer"]], env)
        assert check_package() == package_hash, "Package changed during test"
        assert sha(scene) == details["sceneSha256"], "Original scene changed during test"
        assert sha(original / "ProjectSettings/TagManager.asset") == details["tagManagerSha256"], "Original tags changed during test"
        assert sha(original / "ProjectSettings/DynamicsManager.asset") == details["dynamicsManagerSha256"], "Original collision matrix changed during test"
        status = "passed"
    except (OSError, ValueError, RuntimeError, AssertionError, KeyError, subprocess.SubprocessError) as exc:
        error = repr(exc)[:500]
    result = {"status": status, "error": error, "details": details, "steps": steps,
              "scriptSha256": sha(Path(__file__)), "probeSha256": sha(Path(__file__).with_name("Program.cs")),
              "limits": ["Fixed first-level geometry and candidate Jolt queries.",
                         "Unity runtime collision and movement trajectories are not sampled."]}
    (output / "result.json").write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"status": status, "error": error, "output": str(output)}))
    return 0 if status == "passed" else 1

if __name__ == "__main__":
    sys.exit(main())
