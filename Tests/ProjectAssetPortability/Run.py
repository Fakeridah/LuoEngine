"""Isolated fixtures for the static project asset audit."""

import json
from pathlib import Path
import sys
import tempfile

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "Tools"))
from AuditProjectAssets import audit_project


def main():
    checks = 0

    def check(condition, name):
        nonlocal checks
        if not condition:
            raise AssertionError(name)
        checks += 1
        print("PASS", name)

    with tempfile.TemporaryDirectory(prefix="luo-asset-audit-") as temporary:
        parent = Path(temporary)
        root = parent / "项目 with spaces"
        root.mkdir()
        (root / "Content").mkdir()
        (root / "Content" / "surface.png").write_bytes(b"fixture")
        (root / "Content" / "mesh.obj").write_text("v 0 0 0\n", encoding="utf-8")
        (parent / "outside.png").write_bytes(b"outside")
        project = root / "test.luoproject"
        level = root / "level.json"
        project.write_text(json.dumps({"levels": {"one": "level.json"}}), encoding="utf-8")

        def write_level(objects, **extra):
            level.write_text(json.dumps({"id": "one", "objects": objects, **extra}),
                             encoding="utf-8")

        write_level([{"mesh": "cube", "material": {"normalTexture": "Content\\surface.png"}},
                     {"mesh": "Content/mesh.obj", "material": {}}],
                    textureAnisotropy={"Content/surface.png": 8})
        result = audit_project(project)
        check(result["status"] == "passed" and result["levelsChecked"] == 1,
              "valid project, primitive and Windows separators")
        check(result["uniqueFiles"] == 3, "duplicate references share a file")

        for value in ("../outside.png", str(parent / "outside.png"), "C:\\outside.png",
                      "C:outside.png", "\\outside.png", "Content/missing.png"):
            write_level([{"mesh": "plane", "material": {"baseTexture": value}}])
            result = audit_project(project)
            check(result["status"] == "failed" and len(result["errors"]) == 1,
                  "reject invalid resource " + value)

        project.write_text(json.dumps({"levels": {"one": "../outside.json"}}), encoding="utf-8")
        check(audit_project(project)["status"] == "failed", "reject escaping level")
        project.write_text(json.dumps({"levels": {"other": "level.json"}}), encoding="utf-8")
        write_level([])
        check(audit_project(project)["status"] == "failed", "reject level ID mismatch")
        level.write_text("{", encoding="utf-8")
        check(audit_project(project)["status"] == "failed", "report malformed level")
    print(f"Completed {checks} checks.")


if __name__ == "__main__":
    main()
