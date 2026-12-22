"""Read the graph of the project's generic metallic shader without reading scene assets."""
import hashlib
import json
from pathlib import Path

GRAPH_REL=Path("ExternalPackages/GLTFUtility-master/GLTFUtility-master/Materials/URP/Standard (Metallic).shadergraph")

def audit(path):
    data=path.read_text(encoding="utf-8-sig"); decoder=json.JSONDecoder(); objects=[]; pos=0
    while pos<len(data):
        while pos<len(data) and data[pos].isspace(): pos+=1
        if pos==len(data): break
        obj,pos=decoder.raw_decode(data,pos); objects.append(obj)
    by_id={o.get("m_ObjectId"):o for o in objects}
    root=objects[0]; edges={}
    for edge in root["m_Edges"]:
        src,dst=edge["m_OutputSlot"],edge["m_InputSlot"]
        edges[(dst["m_Node"]["m_Id"],dst["m_SlotId"])]=(src["m_Node"]["m_Id"],src["m_SlotId"])
    def kind(node): return by_id[node]["m_Type"].split(".")[-1]
    def slots(node): return [by_id[s["m_Id"]] for s in by_id[node].get("m_Slots",[])]
    def input_expr(node,name):
        slot=next(s for s in slots(node) if s["m_DisplayName"]==name and s["m_SlotType"]==0)
        source=edges.get((node,slot["m_Id"]))
        return expr(*source) if source else slot.get("m_Value")
    def expr(node,slot):
        obj=by_id[node]; typ=kind(node)
        if typ=="PropertyNode":
            prop=by_id[obj["m_Property"]["m_Id"]]
            return prop.get("m_OverrideReferenceName") or prop.get("m_Name")
        if typ=="SampleTexture2DNode":
            channel=next(s["m_DisplayName"] for s in slots(node) if s["m_Id"]==slot)
            return ["sample",input_expr(node,"Texture"),channel]
        if typ in ("MultiplyNode","SubtractNode"):
            return [typ.removesuffix("Node").lower(),input_expr(node,"A"),input_expr(node,"B")]
        raise ValueError("Unexpected graph node "+typ)
    result={}
    for label in ("SurfaceDescription.Metallic","SurfaceDescription.Smoothness","SurfaceDescription.Occlusion"):
        block=next(o for o in objects if o.get("m_Type","").endswith("BlockNode") and o.get("m_Name")==label)
        node=block["m_ObjectId"]
        target=next((k for k in edges if k[0]==node),None)
        if target is None: raise ValueError("Unconnected block "+label)
        result[label.removeprefix("SurfaceDescription.")]=expr(*edges[target])
    return {"sha256":hashlib.sha256(path.read_bytes()).hexdigest(),"outputs":result}

if __name__=="__main__":
    import argparse
    p=argparse.ArgumentParser(); p.add_argument("--root",type=Path,required=True); a=p.parse_args()
    print(json.dumps(audit(a.root/GRAPH_REL),indent=2))
