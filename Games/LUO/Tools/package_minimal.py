#!/usr/bin/env python3
"""Build the smallest runnable desktop preview package for LuoEngine.

Run from the repository root:
    python Games/LUO/Tools/package_minimal.py --out Out/MinimalPreview --zip Out/minimal-preview.zip

What it does (no source/assets are modified in-place):
  1. Build LUO.Game (Release), LuoNative.dll (CMake Release), and publish the
     NativeAOT LuoPlayer.exe (self-contained, no .NET runtime needed).
  2. Copy only runtime-required files: exe, LuoNative.dll, Shaders,
     ThirdPartyNotices, Games/LUO/{LUO.luoproject,PortalLab.luoproject,Levels,Audio,Content}.
  3. Subset NotoSansCJKsc-{Regular,Bold}.otf to the characters actually used by
     the game (MenuFontCoverage + C# string literals + level/embedded JSON),
     replacing the GB2312 subset (~3.1 MB each -> ~0.45 MB each).
  4. Losslessly re-compress PNGs with Pillow (identical pixels, ~1.9 MB saved).
  5. Optionally write a deflate level 9 zip.

Requires: .NET 8 SDK, CMake/VS 2022 C++, Python 3 with fontTools and Pillow.
Note: refresh the font subset whenever new UI text is added to the game.
"""

import argparse
import codecs
import glob
import os
import re
import shutil
import subprocess
import sys
import zipfile
from pathlib import Path

from PIL import Image
from fontTools import subset

ROOT = Path(__file__).resolve().parents[3]
CMAKE = Path("D:/WeGameApps/VisualStudio/Common7/IDE/CommonExtensions/Microsoft/CMake/CMake/bin/cmake.exe")
LIB_PATHS = ";".join([
    "C:/Program Files (x86)/Windows Kits/10/Lib/10.0.26100.0/um/x64",
    "C:/Program Files (x86)/Windows Kits/10/Lib/10.0.26100.0/ucrt/x64",
    "D:/WeGameApps/VisualStudio/VC/Tools/MSVC/14.44.35207/lib/x64",
])
RUNTIME_DIRS = {
    "Engine/Shaders": "Shaders",
    "Games/LUO/Levels": "Games/LUO/Levels",
    "Games/LUO/Audio": "Games/LUO/Audio",
    "Games/LUO/Content": "Games/LUO/Content",
}
RUNTIME_FILES = [
    "ThirdPartyNotices",
    "Games/LUO/LUO.luoproject",
    "Games/LUO/PortalLab.luoproject",
]


def run(cmd, env=None):
    print("+", " ".join(str(c) for c in cmd), flush=True)
    subprocess.run([str(c) for c in cmd], cwd=ROOT, env=env, check=True)


def build(out: Path):
    run(["dotnet", "build", "Games/LUO/LUO.Game.csproj", "-c", "Release", "-v", "q", "--nologo"])
    run([CMAKE, "--build", "build-native", "--config", "Release", "--target", "LuoNative"])
    env = os.environ.copy()
    env["LIB"] = LIB_PATHS
    run(["dotnet", "publish", "Apps/Player/LuoPlayer.csproj", "-c", "Release", "-r", "win-x64",
         "--self-contained", "true", "-p:DebugType=none", "-o", out], env=env)
    shutil.copy2(ROOT / "build-native/Release/LuoNative.dll", out / "LuoNative.dll")
    for source, destination in RUNTIME_DIRS.items():
        shutil.copytree(ROOT / source, out / destination, dirs_exist_ok=True)
    for f in RUNTIME_FILES:
        src = ROOT / f
        dst = out / f
        if src.is_dir():
            shutil.copytree(src, dst, dirs_exist_ok=True)
        else:
            shutil.copy2(src, dst)
    # Remove non-runtime files that publish may drop into the folder.
    for extra in out.glob("*.pdb"):
        extra.unlink()
    for extra in out.glob("*.dll"):
        if extra.name != "LuoNative.dll":
            extra.unlink()
    (out / "README.txt").write_text(
        "LuoEngine 桌面预览（最小包）\n"
        "双击 LuoPlayer.exe 运行；需要 Windows 10/11 x64 + Direct3D 11，无需安装 .NET 运行时。\n"
        "Tab 环菜单选枪，传送枪左右键放门，F3 碰撞线框。\n",
        encoding="utf-8",
    )


def game_charset() -> str:
    chars = set(chr(c) for c in range(32, 127))
    chars.update("·×–—“”…、。　，：；？！（）【】《》＋－＝／＼｜～％＠＃＄＆＊")
    coverage = ROOT / "Games/LUO/Gameplay/MenuFontCoverage.cs"
    literals = re.findall(r'"((?:[^"\\]|\\.)*)"', coverage.read_text(encoding="utf-8"))
    chars.update(codecs.decode("".join(literals), "unicode_escape"))
    patterns = ["Games/LUO/**/*.cs", "Games/LUO/Levels/*.json", "Games/LUO/Content/*.json"]
    for pat in patterns:
        for path in glob.glob(str(ROOT / pat), recursive=True):
            if "/obj/" in path or "/bin/" in path:
                continue
            chars.update(c for c in Path(path).read_text(encoding="utf-8", errors="replace") if ord(c) > 0x2E80)
    return "".join(sorted(chars))


def shrink_assets(out: Path):
    text = game_charset()
    opts = subset.Options()
    opts.desubroutinize = True
    opts.layout_features = ["*"]
    ui = out / "Games/LUO/Content/UI"
    for name in ("NotoSansCJKsc-Regular.otf", "NotoSansCJKsc-Bold.otf"):
        src = ROOT / "Games/LUO/Content/UI" / name
        font = subset.load_font(str(src), opts)
        s = subset.Subsetter(options=opts)
        s.populate(text=text)
        s.subset(font)
        subset.save_font(font, str(ui / name), opts)
    for png in (out / "Games/LUO/Content").rglob("*.png"):
        im = Image.open(png)
        tmp = png.with_suffix(".png.tmp")
        im.save(tmp, format="PNG", optimize=True, compress_level=9)
        if tmp.stat().st_size < png.stat().st_size:
            os.replace(tmp, png)
        else:
            tmp.unlink()


def write_zip(out: Path, zip_path: Path):
    zip_path.parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        for r, _, files in os.walk(out):
            for f in sorted(files):
                p = Path(r) / f
                z.write(p, p.relative_to(out).as_posix())


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default="Out/MinimalPreview")
    ap.add_argument("--zip", default="")
    ap.add_argument("--assets-only", action="store_true", help="Only re-subset fonts and re-compress PNGs")
    args = ap.parse_args()
    out = (ROOT / args.out).resolve()
    if not args.assets_only:
        if out.exists():
            shutil.rmtree(out)
        build(out)
    shrink_assets(out)
    total = sum(p.stat().st_size for p in out.rglob("*") if p.is_file())
    count = sum(1 for p in out.rglob("*") if p.is_file())
    print(f"MINIMAL PACKAGE: {total / 1048576:.2f} MB, {count} files -> {out}")
    if args.zip:
        zp = (ROOT / args.zip).resolve()
        write_zip(out, zp)
        print(f"ZIP: {zp.stat().st_size / 1048576:.2f} MB -> {zp}")


if __name__ == "__main__":
    main()
