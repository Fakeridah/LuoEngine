"""Create an isolated Unity project with synthetic textures only."""
import argparse
from pathlib import Path
import shutil

ROOT=Path(__file__).resolve().parents[3]
HERE=Path(__file__).resolve().parent

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("project",type=Path)
    project=parser.parse_args().project.resolve()
    project.relative_to(ROOT/"Out")
    project.mkdir(parents=True,exist_ok=False)
    for name in ("Assets/Editor","Packages","ProjectSettings"):
        (project/name).mkdir(parents=True)
    shutil.copyfile(HERE/"Editor/FilterParityCapture.cs",project/"Assets/Editor/FilterParityCapture.cs")
    shutil.copyfile(ROOT/"Tests/Rendering/SamplerProbe/SamplerProbe.shader",project/"Assets/Probe.shader")
    (project/".filter-parity").write_text("FILTER_PARITY_V1\n",encoding="utf-8")
    (project/"ProjectSettings/ProjectVersion.txt").write_text(
        "m_EditorVersion: 6000.6.8f1\nm_EditorVersionWithRevision: 6000.6.8f1 (237b6593792b)\n",encoding="utf-8")
    (project/"Packages/manifest.json").write_text(
        '{"dependencies":{"com.unity.modules.imageconversion":"1.0.0"}}\n',encoding="utf-8")

if __name__=="__main__":
    main()
