"""Compare the saved SimpleKZ perfect-jump branch with the standalone branch."""
import argparse,hashlib,subprocess,tempfile
from pathlib import Path

parser=argparse.ArgumentParser()
parser.add_argument("--unity-root",type=Path,required=True)
parser.add_argument("--game-root",type=Path,required=True)
args=parser.parse_args()
original=args.unity_root/"Assets/Ridah/RidahPlayer/Movement/GokzKzTimerMovement.cs"
target=args.game_root/"Games/LUO/Movement/SourcePlayer.cs"

def block(text,signature,offset=0):
    start=text.index(signature,offset)
    opening=text.index("{",start)
    depth=1
    end=opening+1
    while depth and end<len(text):
        depth+=(text[end]=="{")-(text[end]=="}")
        end+=1
    if depth: raise ValueError(signature)
    return text[start:end]

a=original.read_text(encoding="utf-8-sig")
b=target.read_text(encoding="utf-8-sig")
reference=block(a,"if (_mode == GokzMode.SimpleKz)",a.index("private void ApplyJump(bool perfect)"))
candidate=block(b,"if (perf && Mode == MovementMode.SimpleKz)")
program=r"""
using System;
using N=System.Numerics.Vector3;
using Vector3=System.Numerics.Vector3;
namespace Original {
    struct Vector3 {
        public float x,y,z;
        public Vector3(float x,float y,float z) { this.x=x;this.y=y;this.z=z; }
        public float sqrMagnitude=>x*x+y*y+z*z;
        public float magnitude=>MathF.Sqrt(sqrMagnitude);
        public Vector3 normalized=>magnitude>1e-5f ? this*(1f/magnitude) : new();
        public static Vector3 operator *(Vector3 v,float n)=>new(v.x*n,v.y*n,v.z*n);
    }
    static class Mathf { public static float Min(float a,float b)=>MathF.Min(a,b); }
    enum GokzMode { SimpleKz }
    sealed class View {
        const float HammerUnitsPerUnityUnit=52.4934383202f, UnitScale=1f/HammerUnitsPerUnityUnit;
        GokzMode _mode=GokzMode.SimpleKz;
        int _landingTick=100,_movementTick;
        Vector3 _landingVelocity;
        float _landingPreVelMod,_preVelMod;
        public (N,float) Run(N landing,N horizontal,float landingPre,float currentPre,int elapsed) {
            _landingVelocity=new(landing.X,landing.Y,landing.Z);
            _landingPreVelMod=landingPre; _preVelMod=currentPre; _movementTick=100+elapsed;
            var horizontalVelocity=new Vector3(horizontal.X,horizontal.Y,horizontal.Z);
            // ORIGINAL
            return (new(horizontalVelocity.x,horizontalVelocity.y,horizontalVelocity.z),_preVelMod);
        }
    }
}
namespace Target {
    enum MovementMode { SimpleKz }
    sealed class Player {
        const float HuPerUnit=52.4934383202f, UnitPerHu=1f/HuPerUnit;
        MovementMode Mode=MovementMode.SimpleKz;
        long Tick,lastLanding;
        N landingVelocity;
        float landingPre,pre;
        static N ProjectHorizontal(N v)=>new(v.X,0,v.Z);
        public (N,float) Run(N landing,N initialHorizontal,float landingModifier,float currentPre,int elapsed) {
            landingVelocity=landing; landingPre=landingModifier; pre=currentPre;
            Tick=100+elapsed; lastLanding=100; bool perf=true;
            var horizontal=horizontalInput;
            // TARGET
            return (horizontal,pre);
        }
        // The current horizontal velocity before the jump hook.
        N horizontalInput;
        public (N,float) Compare(N landing,N horizontal,float landingModifier,float currentPre,int elapsed) {
            horizontalInput=horizontal;
            return Run(landing,horizontal,landingModifier,currentPre,elapsed);
        }
    }
}
static class Program {
    static int Main() {
        int count=0; float maxVelocity=0,maxPre=0;
        const float unit=1f/52.4934383202f;
        foreach(float speed in new[] {0f,.001f,.01f,.05f,100f,249.99f,250f,250.01f,300f,380f,500f,1000f})
        foreach(float landingPre in new[] {1f,1.04f,1.104f})
        foreach(float currentPre in new[] {1f,1.02f})
        foreach(int elapsed in new[] {0,1,2,3})
        foreach(var direction in new[] {N.UnitX,-N.UnitZ}) {
            var landing=direction*(speed*unit);
            var horizontal=N.UnitZ*(275f*unit);
            var a=new Original.View().Run(landing,horizontal,landingPre,currentPre,elapsed);
            var b=new Target.Player().Compare(landing,horizontal,landingPre,currentPre,elapsed);
            float dv=N.Distance(a.Item1,b.Item1), dp=MathF.Abs(a.Item2-b.Item2);
            maxVelocity=MathF.Max(maxVelocity,dv); maxPre=MathF.Max(maxPre,dp);
            if (!float.IsFinite(dv) || dv>2e-5f || !float.IsFinite(dp) || dp>1e-6f) {
                Console.WriteLine($"FAIL speed={speed} elapsed={elapsed} landingPre={landingPre} currentPre={currentPre} "+
                    $"sourceVelocity={a.Item1} targetVelocity={b.Item1} sourcePre={a.Item2} targetPre={b.Item2}");
                return 1;
            }
            count++;
        }
        Console.WriteLine($"PASS {count} SimpleKZ perfect-jump cases; max velocity={maxVelocity:G5} pre={maxPre:G5}");
        return 0;
    }
}
"""
program=program.replace("// ORIGINAL",reference).replace("// TARGET",candidate)
with tempfile.TemporaryDirectory(prefix="luo-simple-perf-") as temp:
    root=Path(temp)
    (root/"compare.csproj").write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings></PropertyGroup></Project>',encoding="utf-8")
    (root/"Program.cs").write_text(program,encoding="utf-8")
    for path in (original,target): print(path,hashlib.sha256(path.read_bytes()).hexdigest(),flush=True)
    raise SystemExit(subprocess.run(["dotnet","run","--project",str(root/"compare.csproj"),"-c","Release"]).returncode)