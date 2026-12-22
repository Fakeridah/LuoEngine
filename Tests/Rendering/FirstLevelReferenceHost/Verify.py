"""Verify the archived first-level comparison and optionally the current sources."""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path
import sys

ROOT=Path(__file__).resolve().parents[3]


def sha(path):
    h=hashlib.sha256()
    with path.open("rb") as f:
        for block in iter(lambda:f.read(1024*1024),b""): h.update(block)
    return h.hexdigest()


def require(ok,message):
    if not ok: raise ValueError(message)


def load_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def module(path,name):
    spec=importlib.util.spec_from_file_location(name,path)
    require(spec is not None and spec.loader is not None,"Cannot load verification helper.")
    result=importlib.util.module_from_spec(spec)
    spec.loader.exec_module(result)
    return result


def main():
    parser=argparse.ArgumentParser()
    parser.add_argument("--batch",type=Path,required=True)
    parser.add_argument("--check-current",action="store_true")
    args=parser.parse_args()
    out=args.batch.resolve()
    batch=load_json(out/"batch.json")
    require(batch["result"]=="passed","Capture batch did not pass.")
    require(sha(out/"sources.json")==batch["sourceManifestSha256"],"Source manifest changed.")
    sources=load_json(out/"sources.json")
    for name,digest in sources.items():
        require(sha(out/"stage"/name)==digest,"Frozen source changed.")
    require(len(batch["commands"])==3,"Expected three capture commands.")
    for command in batch["commands"]:
        require(command["exitCode"]==0 and not command["changedSources"],"Capture command failed or source drifted.")
        require((out/command["log"]).is_file(),"Capture log missing.")
    require(set(batch["artifacts"])=={"pose.json","native.png","unity.png","unity-info.json"},"Artifact list differs.")
    capture=out/"bin/LuoCaptureNative.dll"
    if not capture.is_file(): capture=Path(batch["commands"][1]["command"][3])
    require(sha(capture)==batch["captureSha256"] and sha(out/"bin/LuoNative.dll")==batch["physicsSha256"],
            "Native library hash differs.")
    for name,digest in batch["artifacts"].items():
        require(sha(out/name)==digest,"Capture artifact changed: "+name)
    pose=load_json(out/"pose.json")
    camera=load_json(out/"unity-info.json")["camera"]
    require((pose["width"],pose["height"])==(640,360),"Unexpected dimensions.")
    for key in ("position","rotation"):
        for component,value in pose[key].items():
            require(abs(value-camera[key][component])<0.00001,"Camera pose differs.")
    for key in ("verticalFov","near","far"):
        require(abs(pose[key]-camera[key])<0.00001,"Camera projection differs.")
    reader=module(out/"stage/Tests/Rendering/Capture/CompareCaptures.py","capture_reader")
    a,b=(reader.read_rgb(out/name,640,360) for name in ("native.png","unity.png"))
    error=[sum(abs(a[i+j]-b[i+j]) for i in range(0,len(a),3))/(640*360) for j in range(3)]
    count=sum(max(abs(a[i+j]-b[i+j]) for j in range(3))>8 for i in range(0,len(a),3))
    require(len(batch["metrics"]["meanAbsoluteRgb"])==3 and
            all(abs(a-b)<0.000001 for a,b in zip(error,batch["metrics"]["meanAbsoluteRgb"])) and
            count==batch["metrics"]["pixelsOver8"],"Image metrics differ.")
    if args.check_current:
        runner=module(ROOT/"Tests/Rendering/FirstLevelReferenceHost/Run.py","capture_runner")
        current=runner.source_files()
        changed=sorted(k for k in current.keys()|sources.keys() if current.get(k)!=sources.get(k))
        require(not changed,f"Current source differs in {len(changed)} files.")
        for name,digest in batch["unitySettingsAndScene"].items():
            require(sha(runner.UNITY_SOURCE/name)==digest and sha(runner.SANDBOX/name)==digest,
                    "Unity setting or scene changed.")
        info=load_json(out/"unity-info.json")
        for item in info["assets"]:
            for suffix,field in (("","sha256"),(".meta","metaSha256")):
                if item[field]:
                    name=item["path"]+suffix
                    require(sha(runner.UNITY_SOURCE/name)==item[field] and sha(runner.SANDBOX/name)==item[field],
                            "Unity dependency changed.")
    print(json.dumps({"result":"passed","sources":len(sources),"currentChecked":args.check_current,
                      "meanAbsoluteRgb":error,"pixelsOver8":count,
                      "visualParitySignedOff":False},indent=2))
    return 0


if __name__=="__main__":
    try: sys.exit(main())
    except (OSError,ValueError,KeyError,TypeError) as e:
        print("First-level reference verification failed:",e,file=sys.stderr);sys.exit(1)

