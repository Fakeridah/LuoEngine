"""Find serialized and source references for optional LUO gameplay components.

This is a lexical audit of saved text assets and C# files. Runtime creation,
reflection, binary assets and external packages require separate evidence.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import re
from pathlib import Path

TARGETS = {
    "GokzJumpStats": "Assets/Ridah/RidahPlayer/Movement/GokzJumpStats.cs",
    "GokzLocalRecords": "Assets/Ridah/RidahPlayer/Movement/GokzLocalRecords.cs",
    "GokzRaceSession": "Assets/Ridah/RidahPlayer/Movement/GokzRaceSession.cs",
    "GokzZone": "Assets/Ridah/RidahPlayer/Movement/GokzZone.cs",
    "TimeKeeper": "Assets/Ridah/RidahGameplay/Time/TimeKeeper.cs",
    "TimeKeeperAction": "Assets/Ridah/RidahGameplay/Time/TimeKeeperAction.cs",
    "TimeKeeperDisplay": "Assets/Ridah/RidahGameplay/Time/TimeKeeperDisplay.cs",
}


def sha(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def audit(root: Path) -> dict:
    records, patterns, ids = {}, {}, {}
    for name, relative in TARGETS.items():
        source = root / relative
        meta = Path(str(source) + ".meta").read_bytes()
        match = re.search(rb"^guid:\s*([0-9a-f]{32})\s*$", meta, re.M)
        if not match:
            raise ValueError(f"Missing GUID: {relative}")
        ident = match.group(1)
        ids[ident] = name
        patterns[name] = re.compile(rb"\b" + name.encode("ascii") + rb"\b")
        records[name] = {"source": relative, "sourceSha256": sha(source.read_bytes()),
                         "metaSha256": sha(meta), "guid": ident.decode("ascii"),
                         "serializedReferences": [], "codeReferences": []}
    binary_assets = 0
    for path in sorted((root / "Assets").rglob("*")):
        if not path.is_file() or path.suffix.lower() not in (".unity", ".prefab", ".asset", ".cs"):
            continue
        data = path.read_bytes()
        if b"\0" in data[:4096]:
            if path.suffix.lower() != ".cs":
                binary_assets += 1
            continue
        relative = path.relative_to(root).as_posix()
        if path.suffix.lower() == ".cs":
            for name, pattern in patterns.items():
                if pattern.search(data):
                    records[name]["codeReferences"].append({"path": relative, "sha256": sha(data)})
        else:
            for ident, name in ids.items():
                if ident in data:
                    records[name]["serializedReferences"].append({"path": relative, "sha256": sha(data)})
    return {"formatVersion": 1, "scope": "Assets text scenes, prefabs, assets and C# lexical references",
            "binaryAssetsSkipped": binary_assets, "runtimeVerified": False,
            "limitations": ["Binary assets, packages, reflection and runtime creation are not verified.",
                            "A code reference can be a declaration, comment or conditional lookup."],
            "components": records}


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--unity-root", type=Path, required=True)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    result = audit(args.unity_root.resolve())
    data = json.dumps(result, indent=2, ensure_ascii=False) + "\n"
    output = Path(__file__).resolve().parents[1] / "Content/optional-feature-audit.json"
    if args.check:
        if not output.exists() or output.read_text(encoding="utf-8") != data:
            raise SystemExit("Optional feature audit differs")
    else:
        output.write_text(data, encoding="utf-8", newline="\n")
    for name, record in result["components"].items():
        print(f"{name}: serialized={len(record['serializedReferences'])}, code={len(record['codeReferences'])}")


if __name__ == "__main__":
    main()
