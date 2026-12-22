"""Prepare a new minimal Unity project outside the original project."""
import argparse
from pathlib import Path
import shutil

ROOT = Path(__file__).resolve().parents[3]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("project", type=Path)
    args = parser.parse_args()
    project = args.project.resolve()
    project.relative_to(ROOT / "Out")
    project.mkdir(parents=True, exist_ok=False)
    for directory in ("Assets/Editor", "Packages", "ProjectSettings"):
        (project / directory).mkdir(parents=True)
    shutil.copyfile(Path(__file__).parent / "Editor/TangentCapture.cs", project / "Assets/Editor/TangentCapture.cs")
    (project / ".luo-tangent-sandbox").write_text("LUO_TANGENT_SANDBOX_V1\n", encoding="utf-8")
    (project / "ProjectSettings/ProjectVersion.txt").write_text(
        "m_EditorVersion: 6000.6.8f1\nm_EditorVersionWithRevision: 6000.6.8f1 (237b6593792b)\n", encoding="utf-8")
    (project / "Packages/manifest.json").write_text(
        '{"dependencies":{"com.unity.modules.physics":"1.0.0"}}\n', encoding="utf-8")
    print(project)


if __name__ == "__main__":
    main()
