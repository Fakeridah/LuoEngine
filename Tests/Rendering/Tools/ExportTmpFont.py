"""Export a static Alpha8 TMP font asset to a Luo SDF font archive.

Usage: python ExportTmpFont.py input.asset output.luofont
The destination must not exist. The source asset is read without modification.
Only standard, unadorned TMP SDF faces are supported.
"""
import argparse
import hashlib
import json
import math
from pathlib import Path
import re
import zipfile


def number(text, key):
    match = re.search(r"(?m)^\s*" + re.escape(key) + r": (-?[\d.]+(?:e[-+]?\d+)?)\s*$", text, re.I)
    if not match:
        raise ValueError("Missing " + key)
    value = float(match[1])
    if not math.isfinite(value):
        raise ValueError("Invalid " + key)
    return value


def export(source, destination):
    raw = source.read_bytes()
    text = raw.decode("utf-8-sig").replace("\r\n", "\n")
    chunks = re.split(r"(?m)^--- !u!(\d+) &(-?\d+)\s*\n", text)
    objects = {(chunks[i], chunks[i+1]): chunks[i+2] for i in range(1, len(chunks), 3)}
    fonts = [block for (kind, _), block in objects.items()
             if kind == "114" and "  m_GlyphTable:\n" in block and "  m_CharacterTable:\n" in block]
    if len(fonts) != 1:
        raise ValueError("Expected one TMP font asset")
    font = fonts[0]
    atlas_block = font.split("  m_AtlasTextures:\n", 1)[1].split("  m_AtlasWidth:", 1)[0]
    atlas_ids = re.findall(r"- \{fileID: (-?\d+)\}", atlas_block)
    atlases = []
    for atlas_id in atlas_ids:
        if atlas_id == "0":
            break
        block = objects["28", atlas_id]
        w, h, fmt = (int(number(block, k)) for k in ("m_Width", "m_Height", "m_TextureFormat"))
        data = bytes.fromhex(re.search(r"(?m)^  _typelessdata: ([0-9a-fA-F]+)", block)[1])
        if fmt != 1 or w <= 0 or h <= 0 or len(data) != w*h:
            raise ValueError("Expected uncompressed Alpha8 atlas")
        atlases.append((w, h, data))
    if not atlases:
        raise ValueError("No atlases")
    glyph_block = font.split("  m_GlyphTable:\n", 1)[1].split("  m_CharacterTable:", 1)[0]
    glyphs = {}
    for block in re.split(r"(?m)^  - m_Index: ", glyph_block)[1:]:
        index = int(block.splitlines()[0])
        metrics = block.split("    m_Metrics:", 1)[1].split("    m_GlyphRect:", 1)[0]
        rect = block.split("    m_GlyphRect:", 1)[1].split("    m_Scale:", 1)[0]
        glyphs[index] = [number(metrics, k) for k in
                         ("m_Width", "m_Height", "m_HorizontalBearingX", "m_HorizontalBearingY", "m_HorizontalAdvance")]
        glyphs[index] += [int(number(rect, k)) for k in ("m_X", "m_Y", "m_Width", "m_Height")]
        glyphs[index] += [number(block, "m_Scale"), int(number(block, "m_AtlasIndex"))]
    chars = {int(c): int(g) for c, g in re.findall(
        r"  - m_ElementType: \d+\n    m_Unicode: (\d+)\n    m_GlyphIndex: (\d+)", font)}
    pairs = {}
    feature = font.split("    m_GlyphPairAdjustmentRecords:\n", 1)[1].split(
        "    m_MarkToBaseAdjustmentRecords:", 1)[0]
    for block in feature.split("    - m_FirstAdjustmentRecord:")[1:]:
        first, second = block.split("      m_SecondAdjustmentRecord:", 1)
        key = str(int(number(first, "m_GlyphIndex"))) + "," + str(int(number(second, "m_GlyphIndex")))
        pairs[key] = [number(part, k) for part in (first, second)
                      for k in ("m_XPlacement", "m_YPlacement", "m_XAdvance")]
    face = font.split("  m_FaceInfo:", 1)[1].split("  m_Material:", 1)[0]
    def material_value(key):
        match = re.search(r"(?m)^\s*- " + re.escape(key) + r": (-?[\d.]+)\s*$", text)
        if not match:
            raise ValueError("Missing material property " + key)
        return float(match[1])
    if not re.search(r"(?m)^  m_ValidKeywords: \[\]$", text):
        raise ValueError("Shader keywords are not supported")
    for key, expected in (("_OutlineWidth", 0), ("_OutlineSoftness", 0), ("_Sharpness", 0),
                          ("_ScaleX", 1), ("_ScaleY", 1)):
        if material_value(key) != expected:
            raise ValueError("Unsupported material property " + key)
    if not re.search(r"(?m)^    - _FaceColor: \{r: 1, g: 1, b: 1, a: 1\}$", text):
        raise ValueError("Only a white face material is supported")
    manifest = {
        "version": 1, "sourceSha256": hashlib.sha256(raw).hexdigest().upper(),
        "pointSize": number(face, "m_PointSize"), "ascent": number(face, "m_AscentLine"),
        "descent": number(face, "m_DescentLine"), "lineHeight": number(face, "m_LineHeight"),
        "gradient": material_value("_GradientScale"), "weightNormal": material_value("_WeightNormal"),
        "weightBold": material_value("_WeightBold"), "faceDilate": material_value("_FaceDilate"),
        "scaleRatio": material_value("_ScaleRatioA"), "quadPadding": 1.25,
        "atlases": [[w, h] for w, h, _ in atlases],
        "glyphs": glyphs, "characters": chars, "pairs": pairs,
    }
    if not chars or not glyphs or any(g not in glyphs for g in chars.values()):
        raise ValueError("Invalid character table")
    def entry(archive, name, data):
        info = zipfile.ZipInfo(name, date_time=(1980, 1, 1, 0, 0, 0))
        info.compress_type = zipfile.ZIP_DEFLATED
        archive.writestr(info, data, compresslevel=6)
    with zipfile.ZipFile(destination, "x") as archive:
        entry(archive, "manifest.json", json.dumps(manifest, separators=(",", ":"), allow_nan=False))
        for i, (_, _, data) in enumerate(atlases):
            entry(archive, f"atlas/{i}.bin", data)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("destination", type=Path)
    args = parser.parse_args()
    export(args.source, args.destination)
