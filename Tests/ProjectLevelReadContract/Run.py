"""Read every registered level using the published runtime, without running scene behavior."""
import argparse, hashlib, json, subprocess, sys
from pathlib import Path
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent

def sha(path):
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(block)
    return h.hexdigest().upper()

def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("stage", "package", "output"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    stage, package, out = (p.resolve() for p in (args.stage, args.package, args.output))
    if out.exists() or not out.is_relative_to((ROOT / "Out").resolve()) or any(
            out == p or out.is_relative_to(p) for p in (stage, package)):
        raise ValueError("Output must be new and outside inputs.")
    out.mkdir(parents=True)
    steps, status, error = [], "failed", None
    inputs = {n: sha(HERE / n) for n in ("Program.cs", "Run.py")}
    manifest = package / "package-manifest.json"
    snapshot = stage.with_name(stage.name + ".sources.json")
    def run(name, command):
        cmd = [str(x) for x in command]
        log = out / (name + ".log")
        with log.open("wb") as stream:
            code = subprocess.run(cmd, cwd=ROOT, stdout=stream, stderr=subprocess.STDOUT, timeout=180).returncode
        steps.append({"name": name, "exitCode": code, "logSha256": sha(log), "command": cmd})
        if code:
            raise RuntimeError(name + " failed")
    def verify_package():
        data = load(manifest)
        if sha(snapshot) != data["sourceSnapshotManifestSha256"].upper():
            raise ValueError("Source manifest mismatch.")
        for item in data["files"]:
            path = (package / item["path"]).resolve()
            if not path.is_relative_to(package) or path.stat().st_size != item["bytes"] or sha(path) != item["sha256"].upper():
                raise ValueError("Package file mismatch: " + item["path"])
    try:
        initial = (sha(manifest), sha(snapshot))
        verify_package()
        verify = [sys.executable, "-B", ROOT / "Tools/VerifyPublishSources.py", stage]
        run("source-before", verify)
        project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
        props = ET.SubElement(project, "PropertyGroup")
        for key, value in {"OutputType":"Exe","TargetFramework":"net8.0","ImplicitUsings":"enable",
                           "Nullable":"enable","EnableDefaultCompileItems":"false"}.items():
            ET.SubElement(props, key).text = value
        items = ET.SubElement(project, "ItemGroup")
        ET.SubElement(items, "Compile", Include=str(HERE / "Program.cs"))
        for name in ("Luo.Engine", "Luo.Physics", "Luo.Audio", "Luo.Runtime"):
            ref = ET.SubElement(items, "Reference", Include=name)
            ET.SubElement(ref, "HintPath").text = str(package / (name + ".dll"))
        csproj = out / "ProjectLevelRead.csproj"
        ET.ElementTree(project).write(csproj, encoding="utf-8", xml_declaration=True)
        run("build", ["dotnet", "build", csproj, "-c", "Release", "--nologo",
                      "--artifacts-path", out / "artifacts", "-o", out / "bin"])
        run("read-levels", [out / "bin/ProjectLevelRead.exe", package / "Games/LUO/LUO.luoproject"])
        run("source-after", verify)
        verify_package()
        if initial != (sha(manifest), sha(snapshot)) or any(sha(HERE / n) != h for n,h in inputs.items()):
            raise ValueError("Inputs changed during verification.")
        status = "passed"
    except (OSError, ValueError, KeyError, RuntimeError, subprocess.SubprocessError) as ex:
        error = repr(ex)
    result = {"status":status, "error":error, "testSources":inputs, "steps":steps,
              "limits":["Generic deserialization and validation only", "No scene execution or game module loading"]}
    (out / "result.json").write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"status":status, "error":error}))
    return 0 if status == "passed" else 1

if __name__ == "__main__":
    sys.exit(main())
