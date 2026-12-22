"""Audit the serialized catalog's preview and loading image references."""
import argparse
import hashlib
import json
import re
from pathlib import Path


def audit(root: Path) -> dict:
    relative = "Assets/Ridah/GameFramework/Resources/LuoGameCatalog.asset"
    source = root / relative
    raw = source.read_bytes()
    lines = raw.decode("utf-8-sig").splitlines()
    starts = [(i, len(m.group(1)), m.group(2).strip()) for i, line in enumerate(lines)
              if (m := re.match(r"^(\s*)- stableId:\s*(.+)$", line))]
    depths = sorted({indent for _, indent, _ in starts})
    if len(depths) != 3:
        raise ValueError(f"Expected category, chapter, and level depths, found {depths}")
    kinds = ("category", "chapter", "level")
    counts = {kind: {"entries": 0, "previewImage": 0, "loadingBackground": 0} for kind in kinds}
    assigned = []
    for n, (start, indent, ident) in enumerate(starts):
        kind = kinds[depths.index(indent)]
        counts[kind]["entries"] += 1
        end = starts[n + 1][0] if n + 1 < len(starts) else len(lines)
        fields = ("previewImage", "loadingBackground") if kind == "level" else ("previewImage",)
        for field in fields:
            pattern = re.compile(r"^" + " " * (indent + 2) + re.escape(field) + r":\s*(.*)$")
            matches = [m.group(1) for line in lines[start + 1:end] if (m := pattern.match(line))]
            if len(matches) != 1:
                raise ValueError(f"Expected one {field} on {ident}, found {len(matches)}")
            value = matches[0]
            file_id = re.search(r"\bfileID:\s*(-?\d+)", value)
            if not file_id:
                raise ValueError(f"Unrecognized {field} on {ident}: {value}")
            counts[kind][field] += 1
            if int(file_id.group(1)) != 0:
                assigned.append({"id": ident, "field": field, "reference": value})
    return {"source": relative, "sha256": hashlib.sha256(raw).hexdigest(),
            "counts": counts, "assigned": assigned}


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--unity-root", required=True, type=Path)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    target = Path(__file__).resolve().parent.parent / "Content" / "catalog-preview-audit.json"
    result = audit(args.unity_root)
    output = json.dumps(result, ensure_ascii=False, indent=2) + "\n"
    if args.check:
        if not target.exists() or target.read_text(encoding="utf-8") != output:
            raise SystemExit("Catalog preview audit differs; review the source references.")
    else:
        target.write_text(output, encoding="utf-8")
    print(f"Catalog image references: {len(result['assigned'])} assigned; "
          f"{sum(c['entries'] for c in result['counts'].values())} entries")


if __name__ == "__main__":
    main()
