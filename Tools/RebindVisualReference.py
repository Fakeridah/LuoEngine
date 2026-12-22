"""Copy a visual reference after proving a default-only scene schema migration."""

import argparse
import hashlib
import json
from pathlib import Path
import shutil


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--reference", type=Path, required=True)
    parser.add_argument("--new-levels", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    if args.output.exists():
        raise ValueError("Output must be a new directory")
    reference_path = args.reference / "reference.json"
    reference = read(reference_path)
    proof = {"originalReferenceSha256": sha(reference_path), "scenes": {}, "images": {}}
    for scene in reference["scenes"]:
        name = scene["scene"]
        if name not in ("Test_A", "Test_B", "Test_C"):
            raise ValueError("Unexpected scene: " + name)
        new_path = args.new_levels / (name + ".json")
        old = read(new_path)
        additions = 0
        for obj in old["objects"]:
            if "layer" in obj:
                collider_layer = (obj.get("collider") or {}).get("layer", 0)
                if obj["layer"] != 0 or collider_layer != 0:
                    raise ValueError(name + ": layer is not the previous default")
                del obj["layer"]
                additions += 1
            if "tag" in obj:
                if obj["tag"] != "Untagged":
                    raise ValueError(name + ": tag is not the previous default")
                del obj["tag"]
                additions += 1
        # Recreate the exporter's original UTF-8 formatting and require its exact published hash.
        restored = (json.dumps(old, indent=2, ensure_ascii=False) + "\n").encode("utf-8")
        if hashlib.sha256(restored).hexdigest() != scene["sourceSha256"]:
            raise ValueError(name + ": removing defaults does not recover the original reference hash")
        proof["scenes"][name] = {"oldSha256": scene["sourceSha256"], "newSha256": sha(new_path), "defaultFieldsAdded": additions}
        scene["sourceSha256"] = sha(new_path)

    args.output.mkdir(parents=True)
    for scene in reference["scenes"]:
        for view in ("spawn", "detail"):
            filename = scene["scene"] + "-" + view + ".png"
            shutil.copy2(args.reference / filename, args.output / filename)
            proof["images"][filename] = sha(args.output / filename)
    (args.output / "reference.json").write_text(json.dumps(reference, indent=2) + "\n", encoding="utf-8")
    (args.output / "rebind-proof.json").write_text(json.dumps(proof, indent=2) + "\n", encoding="utf-8")
    print("Verified default-only migration and copied original reference images to", args.output)


if __name__ == "__main__":
    main()
