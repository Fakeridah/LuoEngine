"""Compare production files with the verified, isolated proposal result.

A different file is a review item, not proof of a behavioral failure.
"""
from pathlib import Path, PurePosixPath
import argparse
import hashlib
import json
from datetime import datetime, timezone

ROOT = Path(__file__).resolve().parents[3]
HERE = Path(__file__).resolve().parent
DEFAULT = HERE / "ProductionExpected-2026-12-20-r01.json"

def sha(data):
    return hashlib.sha256(data).hexdigest()

def normalized(data):
    if data.startswith(b"\xef\xbb\xbf"):
        data = data[3:]
    return data.replace(b"\r\n", b"\n")

def digest(path):
    if not path.exists():
        return None
    if not path.is_file():
        raise ValueError("Expected a file: " + str(path))
    return sha(normalized(path.read_bytes()))

def patch_paths(text):
    paths = set()
    for line in text.splitlines():
        if line.startswith("--- a/") or line.startswith("+++ b/"):
            name = line[6:].split("\t", 1)[0]
            path = PurePosixPath(name)
            if path.is_absolute() or ".." in path.parts or ":" in name or not name:
                raise ValueError("Invalid patch path: " + name)
            paths.add(path.as_posix())
    if not paths:
        raise ValueError("Patch has no file headers")
    return paths

def classify(baseline, expected, actual):
    if actual == expected:
        return "matches"
    if actual == baseline:
        return "unmerged"
    if actual is None:
        return "missing"
    if expected is None:
        return "unexpected"
    return "different"

def read_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))

def snapshot(stage, evidence, output):
    import VerifyEvidence as verification
    manifest = read_json(evidence / "manifest.json")
    inputs = read_json(evidence / "inputs.json")
    if verification.tree_digest(verification.tree(stage)) != manifest["stageTreeSha256"]:
        raise ValueError("Stage differs from verified evidence")
    touched = {}
    for index, patch in enumerate(manifest["patchOrder"], 1):
        data = (ROOT / patch).read_bytes()
        if sha(data) != inputs.get(patch):
            raise ValueError("Patch differs from evidence: " + patch)
        for name in patch_paths(data.decode("utf-8-sig")):
            touched.setdefault(name, []).append(index)
    records = {}
    for name, patches in sorted(touched.items()):
        original = ROOT / name
        if original.exists():
            if not original.is_file() or sha(original.read_bytes()) != inputs.get(name):
                raise ValueError("Production baseline changed since evidence: " + name)
        elif name in inputs:
            raise ValueError("Production baseline missing: " + name)
        records[name] = {"patches": patches, "baseline": digest(original), "expected": digest(stage / name)}
    result = {
        "normalization": "UTF-8 BOM and CRLF are normalized; file contents otherwise remain exact.",
        "evidence": evidence.relative_to(ROOT).as_posix(),
        "evidenceSha256": sha((evidence / "manifest.json").read_bytes()),
        "stageTreeSha256": manifest["stageTreeSha256"],
        "files": records,
    }
    with output.open("x", encoding="utf-8") as stream:
        json.dump(result, stream, indent=2, ensure_ascii=False)
        stream.write("\n")
    print("Recorded", len(records), "touched files in", output)

def audit(root, expected):
    records = read_json(expected)["files"]
    rows = []
    counts = {}
    for name, item in sorted(records.items()):
        parts = PurePosixPath(name)
        if parts.is_absolute() or ".." in parts.parts or ":" in name or chr(92) in name:
            raise ValueError("Invalid expected path: " + name)
        actual = digest(root / name)
        state = classify(item["baseline"], item["expected"], actual)
        counts[state] = counts.get(state, 0) + 1
        rows.append({"path": name, "patches": item["patches"], "state": state, "actual": actual})
    return {"checkedUtc": datetime.now(timezone.utc).isoformat(),
            "expectedSha256": sha(expected.read_bytes()), "counts": counts, "files": rows}

def self_test():
    assert patch_paths("--- a/a.cs\n+++ b/a.cs\n") == {"a.cs"}
    assert patch_paths("--- /dev/null\n+++ b/a/b.cs\n") == {"a/b.cs"}
    for a, b, c, expected in [
        ("a", "b", "b", "matches"), ("a", "b", "a", "unmerged"),
        (None, "b", None, "unmerged"), ("a", "b", None, "missing"),
        ("a", None, None, "matches"), ("a", None, "c", "unexpected"),
        ("a", "b", "c", "different"),
    ]:
        assert classify(a, b, c) == expected
    assert normalized(b"\xef\xbb\xbfA\r\nB\n") == b"A\nB\n"
    try:
        patch_paths("+++ b/../escape\n")
    except ValueError:
        pass
    else:
        raise AssertionError("Unsafe path accepted")
    print("Production audit self-test passed.")

def main():
    parser = argparse.ArgumentParser()
    sub = parser.add_subparsers(dest="command", required=True)
    snap = sub.add_parser("snapshot")
    snap.add_argument("--stage", type=Path, required=True)
    snap.add_argument("--evidence", type=Path, required=True)
    snap.add_argument("--output", type=Path, default=DEFAULT)
    check = sub.add_parser("check")
    check.add_argument("--root", type=Path, default=ROOT)
    check.add_argument("--expected", type=Path, default=DEFAULT)
    check.add_argument("--report", type=Path)
    check.add_argument("--require-match", action="store_true")
    sub.add_parser("self-test")
    args = parser.parse_args()
    if args.command == "self-test":
        self_test()
    elif args.command == "snapshot":
        snapshot(args.stage.resolve(), args.evidence.resolve(), args.output.resolve())
    else:
        result = audit(args.root.resolve(), args.expected.resolve())
        print(json.dumps(result["counts"], sort_keys=True))
        for row in result["files"]:
            if row["state"] != "matches":
                print(row["state"], ",".join(map(str, row["patches"])), row["path"])
        if args.report:
            with args.report.open("x", encoding="utf-8") as stream:
                json.dump(result, stream, indent=2, ensure_ascii=False)
                stream.write("\n")
        if args.require_match and any(row["state"] != "matches" for row in result["files"]):
            raise SystemExit(1)

if __name__ == "__main__":
    main()
