"""Audit file references serialized in Luo project levels without loading the game."""

import argparse
import json
from pathlib import Path, PureWindowsPath


PRIMITIVES = {"cube", "cylinder", "sphere", "plane"}
TEXTURE_FIELDS = ("baseTexture", "normalTexture", "metalSmoothTexture",
                  "occlusionTexture", "emissionTexture")


def audit_project(project_file):
    project_file = Path(project_file).resolve()
    root = project_file.parent
    errors, references = [], []
    levels_checked = 0

    def resolve_reference(value, location):
        if not isinstance(value, str) or not value.strip():
            errors.append({"location": location, "error": "Expected a nonempty path"})
            return None
        windows = PureWindowsPath(value)
        if windows.drive or windows.root or "\x00" in value:
            errors.append({"location": location, "error": "Path must be relative"})
            return None
        try:
            path = (root / value.replace("\\", "/")).resolve()
            relative = path.relative_to(root).as_posix()
        except (ValueError, OSError, RuntimeError):
            errors.append({"location": location, "error": "Path leaves project or is invalid"})
            return None
        references.append({"location": location, "path": relative})
        if not path.is_file():
            errors.append({"location": location, "path": relative, "error": "File is missing"})
            return None
        return path

    def read_json(path, location):
        try:
            with path.open(encoding="utf-8-sig") as stream:
                data = json.load(stream)
            if not isinstance(data, dict):
                raise ValueError("Expected a JSON object")
            return data
        except (OSError, UnicodeError, ValueError) as error:
            errors.append({"location": location, "error": str(error)})
            return None

    project = read_json(project_file, "project")
    if project is not None:
        levels = project.get("levels")
        if not isinstance(levels, dict) or not levels:
            errors.append({"location": "levels", "error": "Expected a nonempty level map"})
        else:
            for level_id, value in levels.items():
                location = "levels." + level_id
                path = resolve_reference(value, location)
                if path is None:
                    continue
                level = read_json(path, location)
                if level is None:
                    continue
                levels_checked += 1
                if level.get("id") != level_id:
                    errors.append({"location": location, "error": "Level ID mismatch"})
                objects = level.get("objects", [])
                if not isinstance(objects, list):
                    errors.append({"location": location, "error": "Expected an object list"})
                    continue
                for index, obj in enumerate(objects):
                    item = f"{location}.objects[{index}]"
                    if not isinstance(obj, dict):
                        errors.append({"location": item, "error": "Expected an object"})
                        continue
                    mesh = obj.get("mesh", "")
                    if not isinstance(mesh, str):
                        errors.append({"location": item + ".mesh", "error": "Expected a string"})
                    elif mesh and mesh.lower() not in PRIMITIVES:
                        resolve_reference(mesh, item + ".mesh")
                    material = obj.get("material")
                    if material is None:
                        continue
                    if not isinstance(material, dict):
                        errors.append({"location": item + ".material", "error": "Expected an object"})
                        continue
                    for field in TEXTURE_FIELDS:
                        value = material.get(field, "")
                        if value != "":
                            resolve_reference(value, item + ".material." + field)
                anisotropy = level.get("textureAnisotropy", {})
                if not isinstance(anisotropy, dict):
                    errors.append({"location": location + ".textureAnisotropy", "error": "Expected a map"})
                else:
                    for texture in anisotropy:
                        resolve_reference(texture, location + ".textureAnisotropy")

    return {
        "status": "failed" if errors else "passed",
        "scope": "Declared levels and serialized scene mesh/material/anisotropy files",
        "levelsChecked": levels_checked,
        "referencesChecked": len(references),
        "uniqueFiles": len({entry["path"].casefold() for entry in references}),
        "references": references,
        "errors": errors,
        "limitations": "Runtime-generated resources, module dependencies and system fonts are outside this check.",
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("project", type=Path)
    parser.add_argument("--report", type=Path)
    args = parser.parse_args()
    result = audit_project(args.project)
    output = json.dumps(result, indent=2, ensure_ascii=False) + "\n"
    if args.report:
        args.report.parent.mkdir(parents=True, exist_ok=True)
        args.report.write_text(output, encoding="utf-8")
    print(f"{result['status']}: {result['levelsChecked']} levels, "
          f"{result['referencesChecked']} references, {len(result['errors'])} errors")
    return 1 if result["errors"] else 0


if __name__ == "__main__":
    raise SystemExit(main())
