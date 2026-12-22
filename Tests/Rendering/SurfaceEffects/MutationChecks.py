"""Run the surface GPU test against isolated, intentionally broken shaders."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess

MUTATIONS = {
    "distort_scale": ("uv=uv/1.1+.05;", "uv=uv/1.5+.05;"),
    "glitch_time": ("float t = floor(SurfaceTime*20)/10;", "float t = 0;"),
    "distort_alpha": ("return SurfaceSample(uv);", "float4 c=SurfaceSample(uv); return float4(c.rgb,1);"),
}


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--shaders", type=Path, required=True)
    parser.add_argument("--exe", type=Path, required=True)
    parser.add_argument("--capture", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True, help="new output directory")
    args = parser.parse_args()
    shaders, exe, capture, out = (p.resolve() for p in (args.shaders,args.exe,args.capture,args.output))
    out.mkdir(parents=True,exist_ok=False)
    original = (shaders/"SurfaceEffects.hlsl").read_text(encoding="utf-8")
    results = []
    for name,(before,after) in MUTATIONS.items():
        if original.count(before)!=1:
            raise ValueError("Mutation source changed: "+name)
        folder=out/name
        shader_dir=folder/"shaders"
        shader_dir.mkdir(parents=True)
        for shader in shaders.glob("*.hlsl"):
            shutil.copy2(shader,shader_dir/shader.name)
        changed=shader_dir/"SurfaceEffects.hlsl"
        changed.write_text(original.replace(before,after),encoding="utf-8")
        run=subprocess.run([str(exe),str(shader_dir),str(capture),str(folder/"fixtures")],
                           capture_output=True,text=True,errors="replace")
        detected=run.returncode!=0 and "InvalidOperationException" in run.stderr
        results.append({"name":name,"detected":detected,"exitCode":run.returncode,
                        "shaderSha256":sha(changed),"stdout":run.stdout,"stderr":run.stderr})
    report={"shaderSha256":sha(shaders/"SurfaceEffects.hlsl"),"mutations":results}
    (out/"results.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
    print(json.dumps([{k:r[k] for k in ("name","detected","exitCode")} for r in results],indent=2))
    return 0 if all(r["detected"] for r in results) else 1


if __name__=="__main__":
    raise SystemExit(main())
