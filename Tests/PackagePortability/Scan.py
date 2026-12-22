from pathlib import Path
import hashlib
import json
import re
import sys
import time

ROOT = Path(__file__).resolve().parents[2]
TASK = ROOT / "Out/PackagePortabilityR19-20261221-01"
PACKAGE = ROOT / "Out/release/LuoEngine-preview-20261221-r19"


def sha(data):
    return hashlib.sha256(data).hexdigest().upper()


def patterns():
    root = r"D:\Unity\LUO"
    roots = (root, root.replace("\\", "/"), root.replace("\\", "\\\\"))
    boundary = b'(?=[\\\\/\\x00"\\s]|$)'
    result = []
    for encoding in ("utf-8", "utf-16-le"):
        alternatives = b"|".join(re.escape(p.encode(encoding)) for p in roots)
        result.append((encoding, re.compile(b"(?:" + alternatives + b")" + boundary, re.I)))
    return result


def main():
    output = TASK / "result.json"
    if output.exists():
        raise FileExistsError(output)
    registration = json.loads((TASK / "registration.json").read_text(encoding="utf-8-sig"))
    manifest_path = PACKAGE / "package-manifest.json"
    manifest_data = manifest_path.read_bytes()
    if sha(manifest_data) != registration["packageManifestSha256"]:
        raise ValueError("Package manifest changed")
    manifest = json.loads(manifest_data.decode("utf-8-sig"))
    expressions = patterns()
    matches, seen = [], set()
    for entry in manifest["files"]:
        path = (PACKAGE / entry["path"]).resolve()
        if not path.is_relative_to(PACKAGE.resolve()) or path in seen:
            raise ValueError("Invalid or repeated package path")
        seen.add(path)
        data = path.read_bytes()
        if len(data) != entry["bytes"] or sha(data) != entry["sha256"]:
            raise ValueError("Package file changed: " + entry["path"])
        for encoding, expression in expressions:
            offsets = [m.start() for m in expression.finditer(data)]
            if offsets:
                matches.append({"file": entry["path"], "encoding": encoding,
                                "count": len(offsets), "firstOffsets": offsets[:5]})
    actual = {p.resolve() for p in PACKAGE.rglob("*") if p.is_file() and p != manifest_path}
    if actual != seen or manifest_path.read_bytes() != manifest_data:
        raise ValueError("Package changed during scan")
    result = {
        "task": registration["task"], "status": "clear" if not matches else "review-required",
        "verifiedFiles": len(seen), "manifestSha256": sha(manifest_data),
        "scannerSha256": sha(Path(__file__).read_bytes()), "matches": matches,
        "scope": "Literal original-project root paths in UTF-8 and UTF-16LE package files",
        "limitation": "Static strings cannot establish runtime file access or exclude constructed paths.",
        "finished": time.strftime("%Y-%m-%dT%H:%M:%S%z")
    }
    output.write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps(result))
    return 0 if not matches else 1


if __name__ == "__main__":
    sys.exit(main())
