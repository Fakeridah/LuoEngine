from pathlib import Path
import hashlib
import json
import subprocess
import sys

root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root / "Tools"))
from VerifyPublishSources import current_inputs

out = root / "Out/SaveLocationView-20261221-r01"
out.mkdir(exist_ok=False)


def snapshot():
    files = current_inputs()
    for name in ("Tests/SaveLocationView/Program.cs", "Tests/SaveLocationView/SourceCheck.py",
                 "Tests/SaveLocationView/SaveLocationView.csproj", "Tests/SaveLocationView/Run.py",
                 "Tests/Gameplay/BoxTestWorld.cs"):
        files[name] = hashlib.sha256((root / name).read_bytes()).hexdigest()
    return files


def save(name, value):
    (out / name).write_text(json.dumps(value, indent=2, sort_keys=True) + "\n", encoding="utf-8")


before = snapshot()
save("sources-before.json", before)
commands = [[sys.executable, "-B", "Tests/SaveLocationView/SourceCheck.py", "D:/Unity/LUO"],
            ["dotnet", "run", "--project", "Tests/SaveLocationView/SaveLocationView.csproj", "-c", "Release"]]
results = []
for i, command in enumerate(commands):
    with (out / f"step-{i}.log").open("w", encoding="utf-8") as log:
        log.write("Command: " + subprocess.list2cmdline(command) + "\n")
        log.flush()
        result = subprocess.run(command, cwd=root, stdout=log, stderr=subprocess.STDOUT, check=False)
    results.append({"command": command, "exitCode": result.returncode})
    if result.returncode:
        break
after = snapshot()
save("sources-after.json", after)
save("batch.json", {"task": "G-SAVELOCATION-VIEW-20261221-01", "steps": results,
                    "sourcesUnchanged": before == after, "sourceCount": len(before)})
ok = len(results) == len(commands) and all(r["exitCode"] == 0 for r in results) and before == after
print("Save location view", "passed" if ok else "failed", out)
sys.exit(0 if ok else 1)
