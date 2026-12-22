"""Verify the saved landing cue and its original Unity wiring."""
import argparse
import ctypes
import hashlib
import json
import os
from pathlib import Path
import re
import wave

parser = argparse.ArgumentParser()
parser.add_argument("--unity-root", type=Path, required=True)
parser.add_argument("--engine-root", type=Path, required=True)
parser.add_argument("--native", type=Path)
args = parser.parse_args()
paths = [
    "Assets/Ridah/RidahPlayer/Movement/SurfCharacter.cs",
    "Assets/Ridah/RidahPlayer/Movement/GokzKzTimerMovement.cs",
    "Assets/Ridah/RidahPlayer/RidahFPS.prefab",
    "Assets/Ridah/RidahPlayer/Prefabs/Player.prefab",
    "Assets/Ridah/RidahAudio/Player/GrounTile.wav",
    "Assets/Ridah/RidahAudio/Player/GrounTile.wav.meta",
]
def read(path):
    return path.read_text(encoding="utf-8-sig")
def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()
sources = [args.unity_root / p for p in paths]
character, movement, prefab, player = map(read, sources[:4])
guid = re.search(r"^guid: ([0-9a-f]{32})", read(sources[5]), re.M).group(1)
assert re.search(r"landAudio: [^\n]*guid: " + guid, prefab)
assert "landAudio" not in player
assert "_moveData.hasJump && _moveData.grounded && landAudio != null" in character
assert "audioSource.Play();" in character and "_moveData.hasJump = false;" in character
assert "_surfer.MoveData.hasJump = true;" in movement
clip = args.engine_root / "Games/LUO/Audio/landing.wav"
assert sha(clip) == sha(sources[4])
with wave.open(str(clip), "rb") as w:
    audio = {"frames": w.getnframes(), "channels": w.getnchannels(),
             "sampleRate": w.getframerate(), "sampleWidth": w.getsampwidth()}
if args.native:
    native = args.native.resolve()
    with os.add_dll_directory(str(native.parent)):
        lib = ctypes.CDLL(str(native))
        inspect = lib.LuoAudioInspectFile
        inspect.argtypes = [ctypes.c_wchar_p] + [ctypes.POINTER(ctypes.c_int32)] * 3
        inspect.restype = ctypes.c_int32
        frames, channels, rate = (ctypes.c_int32() for _ in range(3))
        if not inspect(str(clip.resolve()), ctypes.byref(frames), ctypes.byref(channels), ctypes.byref(rate)):
            raise RuntimeError("Native audio inspection failed")
        assert (frames.value, channels.value, rate.value) == (audio["frames"], audio["channels"], audio["sampleRate"])
        audio["nativeDecoded"] = True
print(json.dumps({"unitySourceSha256": {p: sha(s) for p, s in zip(paths, sources)},
                  "clipSha256": sha(clip), "audio": audio,
                  "scope": "Jump followed by ground contact. Walking off a ledge does not set hasJump."}, indent=2))
