"""Verify the archived first-level ground-color experiment without a GPU."""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path
import sys

ROOT=Path(__file__).resolve().parents[3]
BASE=ROOT/"Out/FirstLevelReference-20261220-r02"


def sha(path):
    h=hashlib.sha256()
    with path.open("rb") as f:
        for block in iter(lambda:f.read(1024*1024),b""): h.update(block)
    return h.hexdigest()


def require(ok,message):
    if not ok: raise ValueError(message)


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def main():
    parser=argparse.ArgumentParser()
    parser.add_argument("--batch",type=Path,required=True)
    args=parser.parse_args()
    out=args.batch.resolve()
    batch=read(out/"batch.json")
    require(batch["result"]=="passed" and len(batch["commands"])==2,"Batch did not pass.")
    require(all(c["exitCode"]==0 for c in batch["commands"]),"Command failed.")
    require(sha(out/"sources.json")==batch["sourceManifestSha256"],"Input manifest differs.")
    for name,digest in read(out/"sources.json").items():
        require(sha(Path(name))==digest,"Recorded input differs.")
    require(sha(BASE/"sources.json")==batch["baselineSourceManifestSha256"],"Baseline manifest differs.")
    for name,digest in read(BASE/"sources.json").items():
        require(sha(BASE/"stage"/name)==digest,"Frozen baseline differs.")
    for name,digest in batch["artifacts"].items():
        require(sha(out/name)==digest,"Image differs.")
    spec=importlib.util.spec_from_file_location("capture_reader",BASE/"stage/Tests/Rendering/Capture/CompareCaptures.py")
    require(spec is not None and spec.loader is not None,"Cannot load image reader.")
    reader=importlib.util.module_from_spec(spec)
    spec.loader.exec_module(reader)
    images={name:reader.read_rgb(out/name,640,360) for name in
            ("native-before.png","native-corrected.png","native-restored.png")}
    unity=reader.read_rgb(BASE/"unity.png",640,360)
    baseline=reader.read_rgb(BASE/"native.png",640,360)
    def compare(a,b):
        return {"meanAbsoluteRgb":[sum(abs(a[i+j]-b[i+j]) for i in range(0,len(a),3))/(640*360)
                                  for j in range(3)],
                "pixelsOver8":sum(max(abs(a[i+j]-b[i+j]) for j in range(3))>8
                                  for i in range(0,len(a),3))}
    metrics={"beforeVsUnity":compare(images["native-before.png"],unity),
             "correctedVsUnity":compare(images["native-corrected.png"],unity),
             "beforeVsBaseline":compare(images["native-before.png"],baseline),
             "restoredVsBefore":compare(images["native-restored.png"],images["native-before.png"])}
    require(metrics==batch["metrics"],"Recomputed metrics differ.")
    print(json.dumps({"result":"passed","metrics":metrics},indent=2))
    return 0


if __name__=="__main__":
    try: sys.exit(main())
    except (OSError,ValueError,KeyError,TypeError) as e:
        print("Ground parity verification failed:",e,file=sys.stderr);sys.exit(1)

