"""Verify the first-level reference to the URP package's generic Lit material."""
import argparse
import hashlib
import json
from pathlib import Path
import re

HERE=Path(__file__).resolve().parent
RECORD=HERE/"SourceAudit.json"
GUID="31321ba15b8f8eb4c954353edc038b1d"
SCENE="Assets/_Recovery/0.unity"
PACKAGE="com.unity.render-pipelines.universal"


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def audit(root):
    scene=root/SCENE
    reference=re.compile(r"fileID:\s*2100000,\s*guid:\s*"+GUID+r",\s*type:\s*2")
    count=len(reference.findall(scene.read_text(encoding="utf-8-sig")))
    if count!=1:
        raise ValueError(f"Expected one scene material reference, found {count}.")
    lock=json.loads((root/"Packages/packages-lock.json").read_text(encoding="utf-8-sig"))
    version=lock["dependencies"][PACKAGE]["version"]
    candidates=[]
    for path in (root/"Library/PackageCache").glob(PACKAGE+"@*/Runtime/Materials/Lit.mat"):
        meta=Path(str(path)+".meta")
        if meta.is_file() and re.search(r"guid:\s*"+GUID+r"\b",meta.read_text(encoding="utf-8-sig")):
            package=path.parents[2]
            package_info=json.loads((package/"package.json").read_text(encoding="utf-8-sig"))
            if package_info["version"]==version: candidates.append(path)
    if len(candidates)!=1:
        raise ValueError(f"Expected one matching package material, found {len(candidates)}.")
    mat=candidates[0]
    text=mat.read_text(encoding="utf-8-sig")
    def scalar(name):
        m=re.search(r"^\s*- "+re.escape(name)+r":\s*([-\d.]+)\s*$",text,re.M)
        if not m: raise ValueError("Missing "+name)
        return float(m.group(1))
    def color(name):
        m=re.search(r"^\s*- "+re.escape(name)+r":\s*\{r:\s*([-\d.]+),\s*g:\s*([-\d.]+),\s*b:\s*([-\d.]+),\s*a:\s*([-\d.]+)\}",text,re.M)
        if not m: raise ValueError("Missing "+name)
        return [float(x) for x in m.groups()]
    maps={}
    for key in ("_BaseMap","_BumpMap","_MetallicGlossMap","_OcclusionMap","_EmissionMap"):
        m=re.search(r"^\s*- "+re.escape(key)+r":\s*\n\s*m_Texture:\s*\{fileID:\s*(\d+)\}",text,re.M)
        if not m: raise ValueError("Missing "+key)
        maps[key]=int(m.group(1))
    return {"scene":SCENE,"sceneSha256":sha(scene),"guid":GUID,"localId":2100000,
            "referenceCount":count,"package":PACKAGE,"lockedVersion":version,
            "material":"Runtime/Materials/Lit.mat","materialSha256":sha(mat),
            "materialMetaSha256":sha(Path(str(mat)+".meta")),
            "serializedColors":{"_BaseColor":color("_BaseColor"),"_EmissionColor":color("_EmissionColor")},
            "serializedFloats":{k:scalar(k) for k in ("_Metallic","_Smoothness","_Surface","_Cull","_ReceiveShadows")},
            "textureFileIds":maps,
            "note":"Serialized material values. Runtime color-space interpretation and complete scene appearance require separate validation."}


def main():
    p=argparse.ArgumentParser()
    p.add_argument("--source-root",type=Path,required=True)
    p.add_argument("--write",action="store_true")
    args=p.parse_args()
    result=audit(args.source_root)
    if args.write:
        with RECORD.open("x",encoding="utf-8",newline="\r\n") as f: json.dump(result,f,indent=2); f.write("\n")
    else:
        if result!=json.loads(RECORD.read_text(encoding="utf-8-sig")): raise ValueError("Material source changed.")
        print("First-level generic Lit material source verified.")
    return 0


if __name__=="__main__":
    raise SystemExit(main())
