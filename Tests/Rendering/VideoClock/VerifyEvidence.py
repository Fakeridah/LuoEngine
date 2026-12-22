"""Verify Test1 video-clock evidence and optionally the media and native binary."""
import argparse
import hashlib
import json
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
MANIFEST = HERE / "SourceEvidence-2026-12-20-r10.json"
REPORT = HERE / "Evidence-2026-12-20-r10.json"


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def require(condition, message):
    if not condition:
        raise ValueError(message)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--media", type=Path)
    parser.add_argument("--native", type=Path)
    args = parser.parse_args()
    manifest = json.loads(MANIFEST.read_text(encoding="utf-8-sig"))
    report = json.loads(REPORT.read_text(encoding="utf-8-sig"))
    require(sha(REPORT) == manifest["reportSha256"], "Report changed")
    for name, expected in manifest["sources"].items():
        require(sha(ROOT / name) == expected, "Source changed: " + name)
    if args.media:
        require(sha(args.media) == report["mediaSha256"], "Media changed")
    if args.native:
        require(sha(args.native) == report["nativeSha256"], "Native binary changed")
    frames, rate = report["audioFrames"], report["audioSampleRate"]
    duration = report["DurationSeconds"]
    require(frames > 0 and rate > 0 and duration > 0, "Invalid durations")
    require(abs(report["audioSeconds"] - frames / rate) < 1e-9, "Audio duration differs")
    samples = report["samples"]
    for sample in samples:
        age = sample["normalizedSeconds"] - sample["presentedSeconds"]
        require(abs(age - sample["frameAgeSeconds"]) < 1e-9 and -.001 <= age < .25,
                "Invalid frame age")
        require(len(bytes.fromhex(sample["frameSha256"])) == 32, "Invalid frame hash")
    audio = report["audioDrivenSamples"]
    for sample in audio:
        phase = sample["simulatedAudioSamples"] % frames / rate
        require(abs(phase - sample["phaseSeconds"]) < 1e-9, "Invalid audio phase")
    require(audio[0]["frameSha256"] == audio[2]["frameSha256"] == audio[3]["frameSha256"],
            "Audio loop or pause changed the first frame")
    tail = next(s for s in samples if abs(s["requestedSeconds"] - (duration - .01)) < 1e-8)
    require(audio[1]["frameSha256"] == tail["frameSha256"], "Video tail was not held")
    half = next(s for s in samples if abs(s["requestedSeconds"] - .5) < 1e-8)
    require(audio[-1]["frameSha256"] == half["frameSha256"], "Long audio loop phase differs")
    require(report["firstAvailableCallMilliseconds"] < 1000 and
            report["idleCatchupMilliseconds"] > 0, "Progressive timing missing")
    available = report["availableSamples"]
    require(len(available) == 2 and all(s["maxCallMilliseconds"] < 1000 for s in available),
            "Progressive frame calls blocked")
    print("Test1 video-clock evidence verified.")


if __name__ == "__main__":
    main()
