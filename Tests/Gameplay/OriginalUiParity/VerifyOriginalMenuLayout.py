#!/usr/bin/env python3
"""Compare selected base rectangles with the serialized Unity approved menu."""
import argparse
import hashlib
import json
import re
from pathlib import Path

def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def prefab_rectangles(path):
    text = path.read_text(encoding="utf-8-sig")
    parts = re.split(r"(?m)^--- !u!(\d+) &(-?\d+)(?: stripped)?\s*\n", text)
    objects, transforms = {}, {}
    for i in range(1, len(parts), 3):
        kind, ident, body = parts[i:i + 3]
        def value(name):
            m = re.search(r"(?m)^  " + name + r": (.*)$", body)
            return m.group(1).strip() if m else ""
        def reference(name):
            m = re.search(r"fileID: (-?\d+)", value(name))
            return m.group(1) if m else ""
        def xy(name):
            m = re.search(r"x: (-?[\d.]+), y: (-?[\d.]+)", value(name))
            return tuple(map(float, m.groups())) if m else None
        if kind == "1":
            objects[ident] = value("m_Name")
        elif kind == "224":
            transforms[ident] = (reference("m_GameObject"), reference("m_Father"),
                                 xy("m_AnchoredPosition"), xy("m_SizeDelta"))
    def name(ident, seen=()):
        if ident not in transforms or ident in seen:
            return ""
        obj, parent, *_ = transforms[ident]
        return (name(parent, seen + (ident,)) + "/" + objects.get(obj, "?")).strip("/")
    result = {}
    for ident, (_, _, position, size) in transforms.items():
        if position and size:
            result[name(ident)] = (position[0], -position[1], *size)
    return result

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--unity-root", required=True, type=Path)
    parser.add_argument("--engine-root", type=Path, default=Path(__file__).resolve().parents[3])
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    prefab = args.unity_root / "Assets/Ridah/GameFramework/UI/Menu/Prefabs/LuoApprovedMenuView.prefab"
    layout = args.engine_root / "Games/LUO/Gameplay/SecondaryMenuLayout.cs"
    screen = args.engine_root / "Games/LUO/LuoGameModule.ScreenPresentation.cs"
    rectangles = prefab_rectangles(prefab)
    prefix = "LuoApprovedMenuView/Stage/Secondary/"
    cases = [
        ("Heading", layout, r"HeadingBounds\s*=\s*new\(([^)]+)\)"),
        ("Code", layout, r"CodeBounds\s*=\s*new\(([^)]+)\)"),
        ("List", layout, r"ListBounds\s*=\s*new\(([^)]+)\)"),
        ("Footer", layout, r"FooterBounds\s*=\s*new\(([^)]+)\)"),
        ("Preview", layout, r"PreviewBounds\s*=\s*new\(([^)]+)\)"),
        ("Brand", screen, r"DesignRect\(new\((72,\s*44,\s*160,\s*54)\)\)"),
        ("BrandDivider", screen, r"Box\(new\((275,\s*47,\s*2,\s*44)\), LineColor\)"),
    ]
    results = []
    for name, source, pattern in cases:
        match = re.search(pattern, source.read_text(encoding="utf-8-sig"))
        actual = tuple(float(x.strip().rstrip("f")) for x in match.group(1).split(",")) if match else None
        expected = rectangles.get(prefix + name)
        results.append({"element": name, "unity": expected, "engine": actual, "pass": actual == expected and expected is not None})
    report = {"method": "Serialized prefab base rectangles and engine source constants", "sources": {
        str(p): digest(p) for p in (prefab, layout, screen)}, "results": results,
        "limitations": ["Does not compare rendered pixels, runtime layout, fonts, interaction or all pages."]}
    output = json.dumps(report, indent=2, ensure_ascii=False)
    print(output)
    if args.output:
        args.output.parent.mkdir(parents=True, exist_ok=True)
        args.output.write_text(output + "\n", encoding="utf-8")
    return 0 if all(r["pass"] for r in results) else 1

if __name__ == "__main__":
    raise SystemExit(main())
