"""Audit the saved main-menu branch prerequisites. No Unity runtime is required.

This checks serialized references and source code. Runtime loading and the final
rendered frame require separate verification. The assigned artwork is copied unchanged.
"""
from __future__ import annotations

import argparse
import json
import re
import shutil
from pathlib import Path

from export_unity import field, file_guid, guid, parts, read, ref, sha

RAW_IMAGE_SCRIPT = "1344c3c82d62a2a41a3576d8abb8e3ea"  # Unity UGUI RawImage
UI_RESOURCES = ["NotoSansCJKsc-Regular.otf", "NotoSansCJKsc-Bold.otf", "NotoSansCJK-LICENSE.txt"] + [
    f"HomeStage{i:02d}.png" for i in range(8)]


def require(condition: bool, message: str) -> None:
    if not condition:
        raise ValueError(message)


def audit(root: Path) -> dict:
    base = root / "Assets/Ridah/GameFramework"
    paths = {
        "menuScene": base / "Scenes/MainMenu.unity",
        "runtime": base / "LuoMainMenuRuntime.cs",
        "runtimeMeta": base / "LuoMainMenuRuntime.cs.meta",
        "shell": base / "Resources/Menu/LuoMenuShell.prefab",
        "shellMeta": base / "Resources/Menu/LuoMenuShell.prefab.meta",
        "view": base / "UI/Menu/Prefabs/LuoApprovedMenuView.prefab",
        "viewMeta": base / "UI/Menu/Prefabs/LuoApprovedMenuView.prefab.meta",
        "viewScript": base / "UI/Menu/Scripts/LuoApprovedMenuView.cs",
        "viewScriptMeta": base / "UI/Menu/Scripts/LuoApprovedMenuView.cs.meta",
        "artwork": base / "UI/Menu/Art/Approved/ApprovedMenuArtwork.png",
        "artworkMeta": base / "UI/Menu/Art/Approved/ApprovedMenuArtwork.png.meta",
        "regularTmp": base / "Resources/Menu/LuoApprovedSans.asset",
        "boldTmp": base / "UI/Menu/Art/Approved/LuoApprovedSansBold.asset",
    }
    paths.update({"resource:" + name: base / "UI/Menu/Art/Approved" / name for name in UI_RESOURCES})
    scene = parts(read(paths["menuScene"]))
    shell = parts(read(paths["shell"]))
    view = parts(read(paths["view"]))
    runtime_guid = guid(read(paths["runtimeMeta"]))
    view_guid = guid(read(paths["viewScriptMeta"]))
    prefab_guid = guid(read(paths["viewMeta"]))
    require(runtime_guid and view_guid and prefab_guid, "Missing source GUID")

    runtime_components = [(i, b) for i, (t, b) in scene.items()
                          if t == 114 and guid(field(b, "m_Script", "")) == runtime_guid]
    require(len(runtime_components) == 1, "Expected one menu runtime in the scene")
    runtime_go = ref(field(runtime_components[0][1], "m_GameObject", ""))
    require(runtime_go in scene and field(scene[runtime_go][1], "m_IsActive", "") == "1",
            "Menu runtime GameObject is inactive or missing")
    require(field(runtime_components[0][1], "m_Enabled", "") == "1", "Menu runtime is disabled")

    runtime = read(paths["runtime"])
    for token in ('Resources.Load<GameObject>("Menu/LuoMenuShell")',
                  'GetComponentInChildren<LuoApprovedMenuView>(true)',
                  'Find("Stage/HomeArtwork")', 'artwork.texture != null',
                  'if (HasApprovedArtwork()) CreateMenuCamera()', 'else EnsureBackgroundLoaded()',
                  'CameraClearFlags.SolidColor', 'camera.backgroundColor = Color.black',
                  'camera.cullingMask = 0'):
        require(token in runtime, "Menu runtime branch changed: " + token)

    instances = [(i, b) for i, (t, b) in shell.items()
                 if t == 1001 and guid(field(b, "m_SourcePrefab", "")) == prefab_guid]
    require(len(instances) == 1, "Expected one approved view in the menu shell")
    instance = instances[0][1]
    parent_match = re.search(r"^[ \t]*m_TransformParent: (\{[^\r\n]+\})", instance, re.M)
    require(parent_match is not None, "View instance has no shell parent")
    parent = ref(parent_match.group(1))
    visited = set()
    while parent:
        require(parent in shell and shell[parent][0] in (4, 224) and parent not in visited,
                "View instance is outside the shell hierarchy")
        visited.add(parent)
        parent_body = shell[parent][1]
        parent_go = ref(field(parent_body, "m_GameObject", ""))
        require(parent_go in shell and field(shell[parent_go][1], "m_IsActive", "") == "1",
                "View parent is inactive")
        parent = ref(field(parent_body, "m_Father", ""))
        if parent == 0:
            require(field(shell[parent_go][1], "m_Name", "") == "LuoMenuShell",
                    "View instance is outside the shell root")
    require(bool(visited), "View instance has no shell parent")
    for key in ("m_RemovedComponents", "m_RemovedGameObjects", "m_AddedGameObjects", "m_AddedComponents"):
        require(re.search(r"^[ \t]*" + key + r": \[\]$", instance, re.M) is not None,
                "View instance has structural overrides: " + key)

    def game_object(component: int) -> int:
        return ref(field(view[component][1], "m_GameObject", ""))

    scripts = [i for i, (t, b) in view.items()
               if t == 114 and guid(field(b, "m_Script", "")) == view_guid]
    require(len(scripts) == 1, "Expected one approved menu view component")
    view_component = scripts[0]
    require(field(view[view_component][1], "m_Enabled", "") == "1", "View component is disabled")
    view_go = game_object(view_component)
    transforms = {game_object(i): i for i, (t, _) in view.items() if t in (4, 224)}

    def child(parent: int, name: str) -> int:
        matches = []
        for go, transform in transforms.items():
            if go not in view or field(view[go][1], "m_Name", "") != name:
                continue
            parent_transform = ref(field(view[transform][1], "m_Father", ""))
            if parent_transform == transforms.get(parent):
                matches.append(go)
        require(len(matches) == 1, "Missing or ambiguous view child: " + name)
        return matches[0]

    stage = child(view_go, "Stage")
    artwork = child(stage, "HomeArtwork")
    raw_images = [i for i, (t, b) in view.items() if t == 114 and
                  game_object(i) == artwork and guid(field(b, "m_Script", "")) == RAW_IMAGE_SCRIPT]
    require(len(raw_images) == 1, "HomeArtwork must have one RawImage")
    raw = raw_images[0]
    texture = field(view[raw][1], "m_Texture", "")
    require(ref(texture) != 0 and guid(texture) == file_guid(paths["artwork"]), "HomeArtwork texture changed")
    art_transform = view[transforms[artwork]][1]
    require(field(art_transform, "m_AnchorMin") == "{x: 0, y: 1}" and
            field(art_transform, "m_AnchorMax") == "{x: 0, y: 1}" and
            field(art_transform, "m_AnchoredPosition") == "{x: 0, y: 0}",
            "Artwork anchor changed")
    for node in (stage, artwork):
        require(field(view[transforms[node]][1], "m_SizeDelta") == "{x: 1672, y: 941}",
                "Design size changed")
    view_data = view[view_component][1]
    for prop, tmp, font in (("regularFont", "regularTmp", "NotoSansCJKsc-Regular.otf"),
                            ("homeBoldFont", "boldTmp", "NotoSansCJKsc-Bold.otf")):
        tmp_path = paths[tmp]
        font_path = paths["resource:" + font]
        require(guid(field(view_data, prop, "")) == file_guid(tmp_path), "Menu TMP font reference changed: " + prop)
        require(guid(field(read(tmp_path), "m_SourceFontFile", "")) == file_guid(font_path),
                "TMP source font changed: " + font)
    for i in range(8):
        image = paths[f"resource:HomeStage{i:02d}.png"]
        require(any(t == 114 and field(b, "stage", "") == str(i) and
                    guid(field(b, "artwork", "")) == file_guid(image) for t, b in view.values()),
                f"Stage artwork reference changed: {i}")
    script = read(paths["viewScript"])
    require("DesignSize = new Vector2(1672, 941)" in script and
            "Mathf.Min(parent.rect.width / DesignSize.x, parent.rect.height / DesignSize.y)" in script,
            "Stage fitting changed")
    require("x: 0" in view[raw][1] and "width: 1" in view[raw][1] and
            "height: 1" in view[raw][1], "Artwork UV changed")

    # Root placement and sizing overrides are allowed. Name changes on the
    # two path nodes and changes to the required components need a fresh audit.
    critical_names = {stage, artwork}
    critical_components = {view_component, raw}
    for match in re.finditer(r"^[ \t]*- target: (\{[^\r\n]+\})\r?\n[ \t]+propertyPath: ([^\r\n]+)", instance, re.M):
        target, prop = ref(match.group(1)), match.group(2).strip()
        require(not (target in critical_names and prop == "m_Name"), "View path is overridden")
        require(not (target in critical_components and
                     (prop in ("m_Texture", "m_Script", "m_Enabled") or prop.startswith("m_Texture."))),
                "Required view component is overridden")

    return {
        "version": 3,
        "evidence": "saved-source-and-prefab-references",
        "sceneRuntimePresent": True,
        "approvedViewInShell": True,
        "artworkTextureReferenceAssigned": True,
        "artworkOutput": "Content/UI/ApprovedMenuArtwork.png",
        "designSize": [1672, 941],
        "artworkRect": [0, 0, 1672, 941],
        "sourceBranch": "create-black-menu-camera",
        "fallbackBranch": "load-menu-background-additively",
        "runtimeVerified": False,
        "uiResources": ["Content/UI/" + name for name in UI_RESOURCES],
        "sources": {key: {"path": str(path.relative_to(root)).replace("\\", "/"), "sha256": sha(path)}
                    for key, path in paths.items()},
    }


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--unity-root", type=Path, required=True)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    output = Path(__file__).resolve().parents[1] / "Content/menu-audit.json"
    result = json.dumps(audit(args.unity_root.resolve()), ensure_ascii=False, indent=2) + "\n"
    source_art = args.unity_root.resolve() / "Assets/Ridah/GameFramework/UI/Menu/Art/Approved/ApprovedMenuArtwork.png"
    output_art = output.parent / "UI/ApprovedMenuArtwork.png"
    resource_root = args.unity_root.resolve() / "Assets/Ridah/GameFramework/UI/Menu/Art/Approved"
    if args.check:
        for name in UI_RESOURCES:
            dest = output.parent / "UI" / name
            if not dest.exists() or sha(dest) != sha(resource_root / name):
                raise SystemExit("Menu resource is out of date: " + name)
        if not output_art.exists() or sha(output_art) != sha(source_art):
            raise SystemExit("Menu artwork is out of date")
        if not output.exists() or output.read_text(encoding="utf-8") != result:
            raise SystemExit("Menu audit is out of date")
    else:
        output_art.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(source_art, output_art)
        for name in UI_RESOURCES:
            shutil.copyfile(resource_root / name, output.parent / "UI" / name)
        output.write_text(result, encoding="utf-8")
    print("Menu source branch prerequisites verified. Runtime verification remains pending.")


if __name__ == "__main__":
    main()
