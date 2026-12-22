"""Inspect the locked Unity normal graph and corresponding Luo conversion."""
import argparse
import hashlib
import json
from pathlib import Path

ROOT=Path(__file__).resolve().parents[3]
UNITY_GRAPH=Path("ExternalPackages/GLTFUtility-master/GLTFUtility-master/Materials/URP/Standard (Metallic).shadergraph")
GRAPH_SHA="B731C0F69BD3147998E85686AAD06F2CF58E63F21CB6C94132024F7C0BB25B8F"

def sha(p): return hashlib.sha256(p.read_bytes()).hexdigest().upper()
def require(ok,message):
    if not ok: raise ValueError(message)

def graph_normal(path):
    text=path.read_text(encoding="utf-8-sig")
    decoder=json.JSONDecoder()
    objects=[]
    i=0
    while i<len(text):
        while i<len(text) and text[i].isspace(): i+=1
        if i==len(text): break
        obj,i=decoder.raw_decode(text,i)
        objects.append(obj)
    by={o.get("m_ObjectId"):o for o in objects}
    edges={(e["m_InputSlot"]["m_Node"]["m_Id"],e["m_InputSlot"]["m_SlotId"]):
           (e["m_OutputSlot"]["m_Node"]["m_Id"],e["m_OutputSlot"]["m_SlotId"])
           for e in objects[0]["m_Edges"]}
    block=next(o for o in objects if o.get("m_Name")=="SurfaceDescription.NormalTS")
    def visit(node,seen):
        require(node not in seen,"Cycle in normal graph")
        obj=by[node]
        kind=obj["m_Type"].split(".")[-1]
        result={"type":kind}
        if kind=="PropertyNode":
            prop=by[obj["m_Property"]["m_Id"]]
            result["property"]=prop.get("m_OverrideReferenceName") or prop.get("m_DefaultReferenceName")
        if kind=="NormalUnpackNode":
            result["normalMapSpace"]=obj["m_NormalMapSpace"]
        children=[(slot,src) for (dst,slot),src in edges.items() if dst==node]
        if children:
            result["inputs"]={str(slot):visit(src[0],seen|{node}) for slot,src in sorted(children)}
        return result
    return visit(block["m_ObjectId"],set())

def contains(path,terms):
    lines=path.read_text(encoding="utf-8-sig").splitlines()
    found={t:[i for i,line in enumerate(lines,1) if t in line] for t in terms}
    require(all(found.values()),"Source expression changed: "+str(path))
    return {"sha256":sha(path),"lines":found}

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("--unity-root",type=Path,required=True)
    p.add_argument("--output",type=Path,required=True)
    a=p.parse_args()
    graph=a.unity_root/UNITY_GRAPH
    require(sha(graph)==GRAPH_SHA,"Locked shader graph changed")
    normal=graph_normal(graph)
    unpack=normal["inputs"]["0"]
    require(unpack["type"]=="NormalUnpackNode" and unpack["normalMapSpace"]==0,"Normal unpack changed")
    multiply=unpack["inputs"]["0"]
    require(multiply["type"]=="MultiplyNode","Normal scale changed")
    properties=[]
    def collect(node):
        if "property" in node: properties.append(node["property"])
        for child in node.get("inputs",{}).values(): collect(child)
    collect(normal)
    require(set(properties)=={"_BumpMap","_BumpScale"},"Normal graph properties changed")
    sources={
      "Unity shader graph":{"path":UNITY_GRAPH.as_posix(),"sha256":sha(graph)},
      "Unity normal unpack node":contains(a.unity_root/"Library/PackageCache/com.unity.shadergraph@807b608040c3/Editor/Data/Nodes/Artistic/Normal/NormalUnpackNode.cs",
                                         ["Out = UnpackNormal(In)","NormalMapSpace.Tangent"]),
      "Unity packing":contains(a.unity_root/"Library/PackageCache/com.unity.render-pipelines.core@74b1c5924895/ShaderLibrary/Packing.hlsl",
                               ["real3 UnpackNormal(real4 packedNormal)","UNITY_NO_DXT5nm","UnpackNormalMapRGorAG(packedNormal, 1.0)"]),
      "Luo bake":contains(ROOT/"Tests/Rendering/FirstLevelStaticSurfaceHost/StaticSurfaceBake.shader.template",
                          ["UnpackNormalMapRGorAG(s*_NormalScale)","float3(n.x,-n.y,n.z)"]),
      "Luo bake setup":contains(ROOT/"Tests/Rendering/FirstLevelStaticSurfaceHost/LuoFirstLevelStaticSurfaceBake.cs.template",
                                ['GetFloat("_BumpScale")','Slot(m,"_BumpMap")']),
      "Luo shader":contains(ROOT/"Engine/Shaders/Lit.hlsl",["NormalMap.Sample(NormalSampler, input.uv).xyz * 2 - 1"])}
    report={"scope":"Static normal graph and conversion source inspection","normalGraph":normal,"sources":sources,
            "limits":["Unity UnpackNormal selects a platform-dependent branch.",
                      "The bake explicitly selects RGorAG and flips Y.",
                      "Source inspection does not establish runtime texture encoding or explain the face-specific residuals."]}
    a.output.parent.mkdir(parents=True,exist_ok=True)
    with a.output.open("x",encoding="utf-8") as out: json.dump(report,out,indent=2,ensure_ascii=False);out.write("\n")
    print("Normal graph and conversion sources verified")
if __name__=="__main__":
    main()
