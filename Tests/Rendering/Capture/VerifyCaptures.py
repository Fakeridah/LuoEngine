"""Validate PNG integrity and record shadow-variant differences."""
import argparse
import hashlib
import json
from pathlib import Path
import struct
import zlib


def read_png(path, expected_width, expected_height):
    data = path.read_bytes()
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError(f"{path}: invalid PNG signature")
    pos, compressed, ended = 8, bytearray(), False
    while pos < len(data):
        length, = struct.unpack_from(">I", data, pos)
        tag = data[pos+4:pos+8]
        body = data[pos+8:pos+8+length]
        crc, = struct.unpack_from(">I", data, pos+8+length)
        if zlib.crc32(tag+body) & 0xffffffff != crc:
            raise ValueError(f"{path}: invalid {tag!r} CRC")
        if tag == b"IHDR":
            w, h, depth, color, compression, filtering, interlace = struct.unpack(">IIBBBBB", body)
            if (w,h,depth,color,compression,filtering,interlace) != (expected_width,expected_height,8,6,0,0,0):
                raise ValueError(f"{path}: unexpected image format")
        if tag == b"IDAT":
            compressed.extend(body)
        pos += 12+length
        if tag == b"IEND":
            ended = True
            break
    if not ended or pos != len(data):
        raise ValueError(f"{path}: incomplete PNG")
    raw = zlib.decompress(compressed)
    stride = expected_width*4+1
    if len(raw) != stride*expected_height or any(raw[y*stride] != 0 for y in range(expected_height)):
        raise ValueError(f"{path}: unexpected scanlines")
    return b"".join(raw[y*stride+1:(y+1)*stride] for y in range(expected_height))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("captures", type=Path)
    parser.add_argument("levels", type=Path)
    parser.add_argument("--shaders", type=Path)
    parser.add_argument("--sky", type=Path)
    parser.add_argument("--probe", type=Path)
    parser.add_argument("--geometry", type=Path, help="Managed rendering source directory")
    parser.add_argument("--material-conversion", help="Expected recorded material conversion")
    parser.add_argument("--native", type=Path)
    parser.add_argument("--fxaa", choices=("on", "off"), help="Expected FXAA setting")
    parser.add_argument("--dither", choices=("on", "off"), help="Expected dithering setting")
    parser.add_argument("--light-conversion", help="Expected recorded directional light conversion")
    args = parser.parse_args()
    manifest = json.loads((args.captures/"capture.json").read_text(encoding="utf-8"))
    def sha(path):
        return hashlib.sha256(path.read_bytes()).hexdigest()
    if args.shaders:
        actual = {p.name: sha(p) for p in args.shaders.glob("*.hlsl")}
        if actual != manifest["shaderHashes"]:
            raise ValueError("Shaders changed since capture")
    if args.sky and sha(args.sky) != manifest["skyHash"]:
        raise ValueError("Sky changed since capture")
    if args.probe and sha(args.probe) != manifest.get("probeHash"):
        raise ValueError("Ambient probe changed since capture")
    if args.material_conversion and args.material_conversion != manifest.get("materialColorConversion"):
        raise ValueError("Material conversion differs from capture")
    if args.geometry:
        actual = {name: sha(args.geometry/name) for name in ("MeshGeometry.cs", "UnityPrimitiveGeometry.cs")}
        if actual != manifest.get("managedGeometryHashes"):
            raise ValueError("Managed primitive geometry changed since capture")
    if args.fxaa and manifest.get("fastApproximateAntialiasing") is not (args.fxaa == "on"):
        raise ValueError("FXAA setting differs from capture")
    if args.dither and manifest.get("dithering") is not (args.dither == "on"):
        raise ValueError("Dithering setting differs from capture")
    if args.light_conversion and args.light_conversion != manifest.get("lightColorConversion"):
        raise ValueError("Directional light conversion differs from capture")
    if args.native and sha(args.native) != manifest["nativeHash"]:
        raise ValueError("Native renderer changed since capture")
    w, h = manifest["width"], manifest["height"]
    for scene in manifest["scenes"]:
        name = scene["scene"]
        for key in ("camera", "detailCamera"):
            camera = scene[key]
            if abs(camera["verticalFov"] - 73.73979) > .00001 or camera["near"] != .01 or camera["far"] != 1000:
                raise ValueError(f"{name}: unexpected {key} projection")
        digest = hashlib.sha256((args.levels/(name+".json")).read_bytes()).hexdigest()
        if digest != scene["sourceSha256"]:
            raise ValueError(f"{name}: level changed since capture")
        for view in ("spawn", "detail"):
            raw = read_png(args.captures/(name+"-"+view+".png"),w,h)
            no_shadow = read_png(args.captures/(name+"-"+view+"-no-shadows.png"),w,h)
            different = sum(raw[i:i+3] != no_shadow[i:i+3] for i in range(0,len(raw),4))
            print(f"{name} {view} changed pixels {different}")
    print("Capture files and source hashes verified.")


if __name__ == "__main__":
    main()
