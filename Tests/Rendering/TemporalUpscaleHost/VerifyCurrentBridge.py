"""Verify an archived current-source Temporal bridge batch without running the GPU."""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[3]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def require(condition, message):
    if not condition:
        raise ValueError(message)


def load_module(path, name):
    spec = importlib.util.spec_from_file_location(name, path)
    if spec is None or spec.loader is None:
        raise ValueError(f"Cannot load {path}")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--batch", type=Path, required=True)
    parser.add_argument("--check-current", action="store_true")
    args = parser.parse_args()
    out = args.batch.resolve()
    batch = json.loads((out / "batch.json").read_text(encoding="utf-8-sig"))
    require(batch["result"] == "passed", "Batch did not pass")
    require(sha(out / "sources.json") == batch["sourceManifestSha256"], "Source manifest hash differs")
    sources = json.loads((out / "sources.json").read_text(encoding="utf-8-sig"))
    for name, digest in sources.items():
        require(sha(out / "stage" / name) == digest, f"Frozen source differs: {name}")
    commands = batch["commands"]
    require(len(commands) == 4, "Expected four commands")
    for command in commands:
        require(command["exitCode"] == 0 and not command["changedSources"], "Command failed or source drifted")
        require((out / command["log"]).is_file(), f'Missing log: {command["log"]}')
    require(sha(out / "native/Release/LuoCaptureNative.dll") == batch["nativeSha256"], "Native library differs")
    require(sha(out / "bin/Probe.dll") == batch["hostSha256"], "Host probe differs")
    expected_images = {"linear.png", "temporal-first.png", "temporal-stable.png"}
    require(set(batch["images"]) == expected_images, "Unexpected image list")
    for name, digest in batch["images"].items():
        require(sha(out / "host" / name) == digest, f"Image differs: {name}")
    reader = load_module(out / "stage/Tests/Rendering/Capture/CompareCaptures.py", "capture_reader")
    images = {name: reader.read_rgb(out / "host" / name, 512, 384) for name in expected_images}

    def changed(a, b):
        return sum(max(abs(a[i+j] - b[i+j]) for j in range(3)) > 8 for i in range(0, len(a), 3))

    metrics = batch["metrics"]
    require(json.loads((out / "host-probe.log").read_text(encoding="utf-8-sig")) == metrics, "Probe log differs")
    require(changed(images["temporal-first.png"], images["temporal-stable.png"]) ==
            metrics["accumulationPixelsOver8"], "Accumulation metric differs")
    require(changed(images["linear.png"], images["temporal-stable.png"]) ==
            metrics["spatialPixelsOver8"], "Spatial metric differs")
    require(all(metrics[key] is True for key in ("explicitReset", "modeReset", "planReset")), "Reset checks failed")
    if args.check_current:
        runner = load_module(ROOT / "Tests/Rendering/TemporalUpscaleHost/RunCurrentBridge.py", "current_runner")
        current = runner.snapshot()
        different = sorted(name for name in current.keys() | sources.keys() if current.get(name) != sources.get(name))
        require(not different, f"Current source differs in {len(different)} files: {different[:10]}")
    print(json.dumps({"result": "passed", "sources": len(sources), "currentChecked": args.check_current,
                      "metrics": metrics}, indent=2))
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, ValueError, KeyError, TypeError) as error:
        print(f"Temporal archive verification failed: {error}", file=sys.stderr)
        sys.exit(1)

