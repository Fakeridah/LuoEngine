from pathlib import Path
import hashlib
import json
import subprocess
import sys

root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root / "Tools"))
from VerifyPublishSources import current_inputs

out = root / "Out/GameplayJumpstatsCommand-20261221-r02"
out.mkdir(exist_ok=False)


def snapshot():
    files = current_inputs()
    for name in ("Tests/JumpstatsCommand/Program.cs", "Tests/JumpstatsCommand/JumpstatsCommand.csproj",
                 "Tests/JumpstatsCommand/Run.py", "Tests/Gameplay/BoxTestWorld.cs"):
        files[name] = hashlib.sha256((root / name).read_bytes()).hexdigest()
    return files


def save(name, value):
    (out / name).write_text(json.dumps(value, indent=2, sort_keys=True) + "\n", encoding="utf-8")


before = snapshot()
save("sources-before.json", before)
command = ["dotnet", "run", "--project", "Tests/JumpstatsCommand/JumpstatsCommand.csproj", "-c", "Release"]
with (out / "test.log").open("w", encoding="utf-8") as log:
    log.write("Command: " + subprocess.list2cmdline(command) + "\n")
    log.flush()
    result = subprocess.run(command, cwd=root, stdout=log, stderr=subprocess.STDOUT, check=False)
after = snapshot()
save("sources-after.json", after)
save("batch.json", {"task": "G-JUMPSTATS-COMMAND-20261221-01", "command": command,
                    "exitCode": result.returncode, "sourcesUnchanged": before == after,
                    "sourceCount": len(before), "scope": "GOKZ jumpstats command summary and options"})
print("test exit", result.returncode, "sources unchanged", before == after, "log", out / "test.log")
sys.exit(0 if result.returncode == 0 and before == after else 1)
