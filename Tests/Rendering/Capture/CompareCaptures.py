"""Compare fixed-camera sRGB PNG captures with a separately recorded Unity reference."""
import argparse
import hashlib
import json
import math
from pathlib import Path
import re
import struct
import zlib

SIGNATURE = b"\x89PNG\r\n\x1a\n"
SRGB_LINEAR = tuple(v / 12.92 if v <= .04045 else ((v + .055) / 1.055) ** 2.4
                    for v in (i / 255 for i in range(256)))


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def paeth(a, b, c):
    p = a + b - c
    pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
    return a if pa <= pb and pa <= pc else b if pb <= pc else c


def read_rgb(path, width, height):
    """Read non-interlaced 8-bit RGB/RGBA PNG without applying color conversion."""
    data = path.read_bytes()
    if not data.startswith(SIGNATURE):
        raise ValueError(f"{path}: invalid PNG signature")
    pos, header, compressed, ended = 8, None, bytearray(), False
    while pos < len(data):
        if pos + 12 > len(data):
            raise ValueError(f"{path}: truncated PNG chunk")
        size = struct.unpack_from(">I", data, pos)[0]
        end = pos + 12 + size
        if end > len(data):
            raise ValueError(f"{path}: truncated PNG chunk")
        tag, body = data[pos+4:pos+8], data[pos+8:pos+8+size]
        crc = struct.unpack_from(">I", data, pos+8+size)[0]
        if zlib.crc32(tag + body) & 0xffffffff != crc:
            raise ValueError(f"{path}: invalid {tag!r} CRC")
        if tag == b"IHDR":
            if header is not None or size != 13:
                raise ValueError(f"{path}: invalid IHDR")
            header = struct.unpack(">IIBBBBB", body)
        elif tag == b"iCCP":
            raise ValueError(f"{path}: convert ICC-tagged image to untagged or sRGB PNG first")
        elif tag == b"gAMA" and (size != 4 or abs(struct.unpack(">I", body)[0] - 45455) > 5):
            raise ValueError(f"{path}: non-sRGB gamma")
        elif tag == b"IDAT":
            compressed.extend(body)
        elif tag == b"IEND":
            ended = True
            pos = end
            break
        pos = end
    if not ended or pos != len(data) or header is None:
        raise ValueError(f"{path}: incomplete PNG")
    w, h, depth, color, compression, filtering, interlace = header
    if (w, h) != (width, height) or not (0 < w <= 8192 and 0 < h <= 8192):
        raise ValueError(f"{path}: unexpected dimensions {w}x{h}")
    if depth != 8 or color not in (2, 6) or (compression, filtering, interlace) != (0, 0, 0):
        raise ValueError(f"{path}: expected non-interlaced 8-bit RGB or RGBA")
    bpp = 3 if color == 2 else 4
    stride = w * bpp
    expected = (stride + 1) * h
    decoder = zlib.decompressobj()
    raw = decoder.decompress(compressed, expected + 1)
    if len(raw) != expected or not decoder.eof or decoder.unconsumed_tail or decoder.unused_data:
        raise ValueError(f"{path}: invalid PNG scanlines")
    previous = bytearray(stride)
    rgb = bytearray(w * h * 3)
    for y in range(h):
        offset = y * (stride + 1)
        mode = raw[offset]
        row = bytearray(raw[offset+1:offset+1+stride])
        if mode > 4:
            raise ValueError(f"{path}: unsupported PNG filter {mode}")
        if mode:
            for x in range(stride):
                a = row[x-bpp] if x >= bpp else 0
                b = previous[x]
                c = previous[x-bpp] if x >= bpp else 0
                prediction = a if mode == 1 else b if mode == 2 else (a+b)//2 if mode == 3 else paeth(a,b,c)
                row[x] = (row[x] + prediction) & 255
        dst = y * w * 3
        if bpp == 3:
            rgb[dst:dst+w*3] = row
        else:
            for channel in range(3):
                rgb[dst+channel:dst+w*3:3] = row[channel::4]
        previous = row
    return bytes(rgb)


def write_rgb(path, width, height, rgb):
    def chunk(tag, body):
        return struct.pack(">I", len(body)) + tag + body + struct.pack(">I", zlib.crc32(tag+body) & 0xffffffff)
    stride = width * 3
    scanlines = b"".join(b"\0" + rgb[y*stride:(y+1)*stride] for y in range(height))
    path.write_bytes(SIGNATURE + chunk(b"IHDR", struct.pack(">IIBBBBB", width,height,8,2,0,0,0))
                     + chunk(b"sRGB", b"\0") + chunk(b"IDAT", zlib.compress(scanlines)) + chunk(b"IEND", b""))


def number(value):
    result = float(value)
    if not math.isfinite(result):
        raise ValueError("Non-finite camera value")
    return result


def camera_matches(a, b):
    for key in ("verticalFov", "near", "far"):
        if abs(number(a[key]) - number(b[key])) > .0001:
            return False
    for key in ("x", "y", "z"):
        if abs(number(a["position"][key]) - number(b["position"][key])) > .0001:
            return False
    qa = [number(a["rotation"][key]) for key in ("x","y","z","w")]
    qb = [number(b["rotation"][key]) for key in ("x","y","z","w")]
    na, nb = math.sqrt(sum(v*v for v in qa)), math.sqrt(sum(v*v for v in qb))
    if abs(na-1) > .001 or abs(nb-1) > .001:
        return False
    qa, qb = [v/na for v in qa], [v/nb for v in qb]
    return min(max(abs(x-y) for x,y in zip(qa,qb)), max(abs(x+y) for x,y in zip(qa,qb))) <= .0001


def scene_map(manifest):
    result = {}
    for scene in manifest["scenes"]:
        name = scene["scene"]
        if not re.fullmatch(r"[A-Za-z0-9_-]+", name) or name in result:
            raise ValueError(f"Invalid or duplicate scene name {name!r}")
        result[name] = scene
    if not result:
        raise ValueError("No scenes in manifest")
    return result


def validate(candidate, reference, export):
    if reference.get("renderer") != "Unity" or reference.get("colorSpace") != "sRGB":
        raise ValueError("Reference must declare renderer Unity and colorSpace sRGB")
    for key in ("captureMethod", "renderSettings"):
        if not isinstance(reference.get(key), str) or not reference[key].strip():
            raise ValueError(f"Reference must describe {key}")
    if (candidate["width"],candidate["height"]) != (reference["width"],reference["height"]):
        raise ValueError("Capture dimensions differ")
    cs, rs = scene_map(candidate), scene_map(reference)
    if cs.keys() != rs.keys():
        raise ValueError("Capture scene sets differ")
    sources = {}
    for item in export["scenes"]:
        name = Path(item["source"]).stem
        if name in sources:
            raise ValueError(f"Duplicate exported scene {name}")
        sources[name] = item["sha256"]
    for name, c in cs.items():
        r = rs[name]
        hashes = (c["sourceSha256"], r["sourceSha256"], r["unitySceneSha256"], sources.get(name))
        if not all(isinstance(h, str) and re.fullmatch(r"[0-9a-f]{64}", h) for h in hashes):
            raise ValueError(f"{name}: invalid source hash")
        if hashes[0] != hashes[1] or hashes[2] != hashes[3]:
            raise ValueError(f"{name}: source hash mismatch")
        for key in ("camera", "detailCamera"):
            if not camera_matches(c[key], r[key]):
                raise ValueError(f"{name}: {key} projection or pose differs")
    return cs


def compare(a, b, threshold):
    if len(a) != len(b) or not a or len(a) % 3:
        raise ValueError("RGB buffers differ")
    pixels = len(a) // 3
    absolute = square = linear_absolute = linear_square = 0.0
    peak = over = 0
    heat = bytearray(len(a))
    for i in range(0, len(a), 3):
        dmax = 0
        for k in range(3):
            x, y = a[i+k], b[i+k]
            d = abs(x-y)
            absolute += d
            square += d*d
            ld = abs(SRGB_LINEAR[x] - SRGB_LINEAR[y])
            linear_absolute += ld
            linear_square += ld*ld
            dmax = max(dmax, d)
        peak = max(peak, dmax)
        over += dmax > threshold
        v = min(255, dmax*4)
        heat[i:i+3] = bytes((v,v,v))
    n = len(a)
    return {
        "meanAbsSrgb": absolute/(n*255), "rmseSrgb": math.sqrt(square/n)/255,
        "meanAbsLinear": linear_absolute/n, "rmseLinear": math.sqrt(linear_square/n),
        "maxChannelDifference": peak, "pixelsOverThreshold": over,
        "fractionOverThreshold": over/pixels
    }, heat


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--candidate", required=True, type=Path, help="Independent captures directory")
    p.add_argument("--reference", required=True, type=Path, help="Unity images and reference.json directory")
    p.add_argument("--export-report", required=True, type=Path)
    p.add_argument("--levels", type=Path, help="Optionally verify current exported level files")
    p.add_argument("--unity-root", type=Path, help="Optionally verify original Unity scene files")
    p.add_argument("--out", required=True, type=Path)
    p.add_argument("--variant", choices=("default","no-shadows"), default="no-shadows")
    p.add_argument("--threshold", type=int, default=8, help="8-bit per-channel difference threshold")
    p.add_argument("--fail-mae", type=float, help="Optional maximum mean absolute sRGB error, 0..1")
    p.add_argument("--fail-fraction-over", type=float, help="Optional maximum fraction of pixels over the channel threshold, 0..1")
    args = p.parse_args()
    if (not 0 <= args.threshold <= 255 or (args.fail_mae is not None and not 0 <= args.fail_mae <= 1)
            or (args.fail_fraction_over is not None and not 0 <= args.fail_fraction_over <= 1)):
        p.error("Invalid threshold")
    if args.out.resolve() in (args.candidate.resolve(), args.reference.resolve()):
        p.error("Output must be separate from the input directories")
    cm = args.candidate/"capture.json"
    rm = args.reference/"reference.json"
    candidate = json.loads(cm.read_text(encoding="utf-8-sig"))
    reference = json.loads(rm.read_text(encoding="utf-8-sig"))
    export = json.loads(args.export_report.read_text(encoding="utf-8-sig"))
    scenes = validate(candidate, reference, export)
    if args.levels:
        for name, scene in scenes.items():
            if sha(args.levels/(name+".json")) != scene["sourceSha256"]:
                raise ValueError(f"{name}: exported level file changed")
    if args.unity_root:
        root = args.unity_root.resolve()
        for item in export["scenes"]:
            name = Path(item["source"]).stem
            if name not in scenes:
                continue
            path = (root/item["source"]).resolve()
            if not path.is_relative_to(root) or sha(path) != item["sha256"]:
                raise ValueError(f"{name}: Unity scene file changed")
    w, h = candidate["width"], candidate["height"]
    args.out.mkdir(parents=True, exist_ok=True)
    results = []
    failed = False
    for scene in scenes:
        for view in ("spawn", "detail"):
            stem = f"{scene}-{view}"
            suffix = "-no-shadows" if args.variant == "no-shadows" else ""
            cp, rp = args.candidate/(stem+suffix+".png"), args.reference/(stem+".png")
            metrics, heat = compare(read_rgb(cp,w,h), read_rgb(rp,w,h), args.threshold)
            diff = args.out/(stem+"-diff.png")
            write_rgb(diff,w,h,heat)
            results.append({"scene":scene,"view":view,"candidateSha256":sha(cp),
                            "referenceSha256":sha(rp),"diff":diff.name,**metrics})
            print(f"{stem}: sRGB MAE {metrics['meanAbsSrgb']:.6f}, "
                  f"linear MAE {metrics['meanAbsLinear']:.6f}, "
                  f"pixels over threshold {metrics['fractionOverThreshold']:.2%}")
            failed |= args.fail_mae is not None and metrics["meanAbsSrgb"] > args.fail_mae
            failed |= args.fail_fraction_over is not None and metrics["fractionOverThreshold"] > args.fail_fraction_over
    report = {"candidateManifestSha256":sha(cm),"referenceManifestSha256":sha(rm),
              "exportReportSha256":sha(args.export_report),"variant":args.variant,
              "levelFilesVerified":bool(args.levels),"unitySceneFilesVerified":bool(args.unity_root),
              "threshold":args.threshold,"failMae":args.fail_mae,"failFractionOver":args.fail_fraction_over,
              "captureMethod":reference["captureMethod"],
              "colorSpace":"sRGB","renderSettings":reference["renderSettings"],"diffScale":4,"results":results}
    (args.out/"comparison.json").write_text(json.dumps(report,indent=2)+"\n",encoding="utf-8")
    return 1 if failed else 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except (OSError, ValueError, KeyError, TypeError, zlib.error) as exc:
        raise SystemExit(f"Comparison failed: {exc}")
