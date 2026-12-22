"""Verify the serialized Test1 screen-disturb toggle and the captured active URP path."""
import argparse
import hashlib
import json
from pathlib import Path
import re

BASE = "Assets/Ridah/RidahRendering/PostProcessing/Test"
SCENE = BASE + "/Test1.unity"
TOGGLE = BASE + "/banrf.cs"
FEATURE = BASE + "/ScreenDisturbRendererFeature.cs"
TARGET = BASE + "/New Universal Render Pipeline Asset_Renderer.asset"
TARGET_PIPELINE = BASE + "/New Universal Render Pipeline Asset.asset"


def require(condition, message):
    if not condition:
        raise ValueError(message)


def digest(data):
    return hashlib.sha256(data).hexdigest()


def documents(text):
    matches = list(re.finditer(r"(?m)^--- !u!(\d+) &(-?\d+)[^\r\n]*", text))
    return {int(m.group(2)): (int(m.group(1)), text[m.end():matches[i + 1].start()
            if i + 1 < len(matches) else len(text)]) for i, m in enumerate(matches)}


def field(body, name, pattern):
    match = re.search(r"(?m)^  " + re.escape(name) + r":\s*" + pattern, body)
    require(match is not None, "Missing field " + name)
    return match.group(1)


def guid_meta(read, path):
    match = re.search(r"(?m)^guid:\s*([0-9a-f]{32})\s*$", read(path + ".meta"))
    require(match is not None, "Missing GUID for " + path)
    return match.group(1)


def script_documents(docs, guid):
    return [(fid, body) for fid, (_, body) in docs.items()
            if re.search(r"m_Script:\s*\{[^}\r\n]*guid:\s*" + guid + r"\b", body)]


def pipeline_renderers(body):
    match = re.search(r"(?s)  m_RendererDataList:(.*?)  m_DefaultRendererIndex:\s*(-?\d+)", body)
    require(match is not None, "Missing renderer list or default index")
    return re.findall(r"guid:\s*([0-9a-f]{32})", match.group(1)), int(match.group(2))


def audit_feature(root, audit_path):
    sources = {}
    def read(relative):
        raw = (root / relative).read_bytes()
        sources[relative] = digest(raw)
        return raw.decode("utf-8-sig", errors="replace")

    scene = read(SCENE)
    audit_bytes = audit_path.read_bytes()
    audit = json.loads(audit_bytes.decode("utf-8-sig"))
    require(audit["scenePath"] == SCENE and audit["sceneSha256"] == sources[SCENE],
            "The editor audit is for a different scene")
    toggle_guid = guid_meta(read, TOGGLE)
    feature_guid = guid_meta(read, FEATURE)
    target_guid = guid_meta(read, TARGET)
    toggle_source = read(TOGGLE)
    feature_source = read(FEATURE)
    require("renderer2DData.rendererFeatures" in toggle_source and
            re.search(r"SetActive\(\s*toggle\.gameObject\.activeInHierarchy\s*\)", toggle_source)
            and "typeof(ScreenDisturbRendererFeature)" in toggle_source,
            "Toggle behavior changed; review the source")
    require("class ScreenDisturbRendererFeature" in feature_source,
            "Feature type changed; review the source")

    docs = documents(scene)
    toggles = script_documents(docs, toggle_guid)
    require(len(toggles) == 1, "Expected one toggle component")
    _, toggle = toggles[0]
    require(field(toggle, "renderer2DData", r"\{[^}\r\n]*guid:\s*([0-9a-f]{32})") == target_guid,
            "Toggle references a different renderer")
    target_object = int(field(toggle, "toggle", r"\{fileID:\s*(-?\d+)"))
    toggle_enabled = int(field(toggle, "m_Enabled", r"(\d+)")) == 1
    go = int(field(toggle, "m_GameObject", r"\{fileID:\s*(-?\d+)"))
    transforms = {int(field(body, "m_GameObject", r"\{fileID:\s*(-?\d+)")): (fid, body)
                  for fid, (kind, body) in docs.items() if kind in (4, 224)}
    def hierarchy_active(game_object):
        visited = set()
        while game_object:
            require(game_object not in visited, "Transform cycle")
            visited.add(game_object)
            kind, body = docs[game_object]
            require(kind == 1, "Expected a GameObject")
            if field(body, "m_IsActive", r"(\d+)") != "1":
                return False
            _, transform = transforms[game_object]
            parent = int(field(transform, "m_Father", r"\{fileID:\s*(-?\d+)"))
            game_object = 0 if parent == 0 else int(field(
                docs[parent][1], "m_GameObject", r"\{fileID:\s*(-?\d+)"))
        return True

    target_docs = documents(read(TARGET))
    features = script_documents(target_docs, feature_guid)
    require(len(features) == 1, "Expected one ScreenDisturb feature in target")
    feature_id, feature = features[0]
    target_text = (root / TARGET).read_text(encoding="utf-8-sig")
    match = re.search(r"(?s)  m_RendererFeatures:(.*?)  m_RendererFeatureMap:", target_text)
    require(match is not None and re.search(r"fileID:\s*" + str(feature_id) + r"\b", match.group(1)),
            "Feature is not listed on the target renderer")
    target_pipeline = read(TARGET_PIPELINE)
    target_list, _ = pipeline_renderers(target_pipeline)
    require(target_guid in target_list, "Target pipeline no longer uses the target renderer")

    pipeline_path = audit["pipelinePath"]
    pipeline_text = read(pipeline_path)
    pipeline_guids, default_index = pipeline_renderers(pipeline_text)
    require(default_index == audit["defaultRendererIndex"], "Default renderer index changed")
    require(audit["cameraRendererIndex"] == -1, "Review explicit camera renderer selection")
    renderer_paths = [item["path"] for item in audit["rendererData"]]
    require(len(renderer_paths) == len(pipeline_guids), "Renderer list changed")
    require([guid_meta(read, path) for path in renderer_paths] == pipeline_guids,
            "Editor and serialized renderer lists differ")
    require(target_guid not in pipeline_guids, "The toggle now targets an active renderer")
    require(all(item["type"] != "ScreenDisturbRendererFeature" for renderer in audit["rendererData"]
                for item in renderer["features"]), "An active pipeline renderer contains ScreenDisturb")
    for path in renderer_paths:
        require(not script_documents(documents(read(path)), feature_guid),
                "ScreenDisturb is serialized on an active pipeline renderer")
    read("ProjectSettings/GraphicsSettings.asset")
    read("ProjectSettings/QualitySettings.asset")
    return {
        "scene": SCENE, "editorAuditSha256": digest(audit_bytes),
        "quality": audit["quality"], "pipeline": pipeline_path,
        "cameraRenderer": audit["cameraRenderer"], "cameraRendererIndex": audit["cameraRendererIndex"],
        "defaultRendererIndex": default_index, "pipelineRenderers": renderer_paths,
        "toggle": {"enabled": toggle_enabled, "ownerActiveInHierarchy": hierarchy_active(go),
                   "targetActiveInHierarchy": hierarchy_active(target_object),
                   "targetRenderer": TARGET, "targetFeatureFileId": feature_id,
                   "targetFeatureSerializedActive": field(feature, "m_Active", r"(\d+)") == "1"},
        "finding": "The serialized toggle changes ScreenDisturb on a renderer outside the captured active pipeline.",
        "limits": "Edit-mode audit and serialized references only. Runtime quality changes, reflection and script mutations are not evaluated.",
        "sourceSha256": dict(sorted(sources.items())),
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity-root", type=Path, required=True)
    parser.add_argument("--audit", type=Path, required=True)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--output", type=Path)
    mode.add_argument("--verify", type=Path)
    args = parser.parse_args()
    result = audit_feature(args.unity_root, args.audit)
    if args.verify:
        require(json.loads(args.verify.read_text(encoding="utf-8-sig")) == result, "Evidence differs")
        print("Test1 feature toggle evidence verified.")
    else:
        with args.output.open("x", encoding="utf-8", newline="\n") as stream:
            json.dump(result, stream, indent=2, ensure_ascii=False)
            stream.write("\n")
        print("Test1 feature toggle evidence written.")


if __name__ == "__main__":
    main()
