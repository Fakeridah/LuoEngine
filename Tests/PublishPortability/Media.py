"""Check audio and video decoding in the published native library."""

import argparse
import ctypes as c
import hashlib
import json
from pathlib import Path
import sys


class VideoInfo(c.Structure):
    _fields_ = [("width", c.c_int32), ("height", c.c_int32), ("duration100ns", c.c_int64)]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def main():
    parser = argparse.ArgumentParser()
    for name in ("package", "fixtures", "result"):
        parser.add_argument(name, type=Path)
    args = parser.parse_args()
    package, fixtures, result = (p.resolve() for p in (args.package, args.fixtures, args.result))
    if result.exists():
        raise ValueError("Result must be new")
    manifest = json.loads((package / "package-manifest.json").read_text(encoding="utf-8-sig"))
    entries = {f["path"]: f["sha256"].upper() for f in manifest["files"]}
    if sha(package / "LuoNative.dll") != entries["LuoNative.dll"]:
        raise ValueError("Native library mismatch")
    audio_path, video_path = fixtures / "tone.wav", fixtures / "fixture.mp4"
    hashes = {p.name: sha(p) for p in (audio_path, video_path)}
    dll = c.WinDLL(str(package / "LuoNative.dll"))
    inspect = dll.LuoAudioInspectFile
    inspect.argtypes = [c.c_wchar_p, c.POINTER(c.c_int32), c.POINTER(c.c_int32), c.POINTER(c.c_int32)]
    inspect.restype = c.c_int32
    frames, channels, rate = c.c_int32(), c.c_int32(), c.c_int32()
    if inspect(str(audio_path), c.byref(frames), c.byref(channels), c.byref(rate)) != 1:
        raise RuntimeError("Audio inspection failed")
    if (frames.value, channels.value, rate.value) != (48000, 1, 48000):
        raise RuntimeError("Unexpected audio metadata")
    open_video, read, close = dll.LuoVideoOpen, dll.LuoVideoRead, dll.LuoVideoClose
    open_video.argtypes, open_video.restype = [c.c_wchar_p, c.POINTER(VideoInfo)], c.c_void_p
    read.argtypes, read.restype = [c.c_void_p, c.POINTER(c.c_uint8), c.c_size_t, c.POINTER(c.c_int64)], c.c_int32
    close.argtypes, close.restype = [c.c_void_p], None
    info = VideoInfo()
    handle = open_video(str(video_path), c.byref(info))
    if not handle:
        raise RuntimeError("Video open failed")
    times = []
    try:
        if (info.width, info.height) != (96, 64):
            raise RuntimeError("Unexpected video dimensions")
        buffer = (c.c_uint8 * (info.width * info.height * 4))()
        for _ in range(20):
            timestamp = c.c_int64()
            code = read(handle, buffer, len(buffer), c.byref(timestamp))
            if code == 0:
                break
            if code != 1:
                raise RuntimeError("Video read failed")
            times.append(timestamp.value)
        if len(times) != 8 or times != sorted(times):
            raise RuntimeError("Unexpected video timestamps")
    finally:
        close(handle)
    if hashes != {p.name: sha(p) for p in (audio_path, video_path)}:
        raise RuntimeError("Fixtures changed")
    report = {"status": "passed", "nativeSha256": entries["LuoNative.dll"], "fixtures": hashes,
              "audio": {"frames": frames.value, "channels": channels.value, "rate": rate.value},
              "video": {"width": info.width, "height": info.height, "timestamps100ns": times}}
    result.write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(json.dumps(report))
    return 0


if __name__ == "__main__":
    sys.exit(main())
