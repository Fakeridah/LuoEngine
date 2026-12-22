"""Compare the saved Unity KZTimer prestrafe method with the standalone rule.

This runs the original method with a small Unity math adapter. It does not run
Unity, physics, or the player input pipeline. Requires Python 3 and .NET 8.
"""
import argparse
import hashlib
import pathlib
import subprocess
import tempfile
from xml.sax.saxutils import escape

parser = argparse.ArgumentParser()
parser.add_argument("--unity-root", required=True, type=pathlib.Path)
parser.add_argument("--game-root", type=pathlib.Path,
                    default=pathlib.Path(__file__).resolve().parents[2])
args = parser.parse_args()
source = args.unity_root / "Assets/Ridah/RidahPlayer/Movement/GokzKzTimerMovement.cs"
candidate = args.game_root / "Games/LUO/Movement/KzTimerPrestrafe.cs"
text = source.read_text(encoding="utf-8-sig")
start = text.index("private float UpdatePrestrafeModifier(bool grounded)")
end = text.index("private float UpdateSimplePrestrafeModifier(bool grounded)", start)
methods = text[start:end]
if "private float GetClientMovingDirection()" not in methods:
    raise SystemExit("Unexpected Unity source layout")
for name, value in {
    "PreTickIncrement": "0.0009f", "PreTickIncrementFast": "0.001f",
    "PreTickDecrement": "0.04f", "PreTickTurnDecay": "0.0045f",
    "PreTickTurnWindow": "75",
}.items():
    import re
    if not re.search(r"\b" + name + r"\s*=\s*" + re.escape(value) + r"\s*;", text):
        raise SystemExit("Unity constant changed: " + name)

adapter = r"""
using System;
using LUO.Game.Movement;

struct Vector3 {
    public float x, y, z;
    public Vector3(float x, float y, float z) { this.x=x; this.y=y; this.z=z; }
    public static Vector3 forward => new(0,0,1);
    public static Vector3 up => new(0,1,0);
    public float sqrMagnitude => x*x+y*y+z*z;
    public float magnitude => MathF.Sqrt(sqrMagnitude);
    public Vector3 normalized { get { var v=this; v.Normalize(); return v; } }
    public void Normalize() { float n=magnitude; if(n>1e-8f){x/=n;y/=n;z/=n;} else this=new(); }
    public static float Dot(Vector3 a, Vector3 b) => a.x*b.x+a.y*b.y+a.z*b.z;
    public static Vector3 ProjectOnPlane(Vector3 v, Vector3 n) {
        float d=Dot(n,n); if(d<1e-8f)return v;
        float k=Dot(v,n)/d; return new(v.x-n.x*k,v.y-n.y*k,v.z-n.z*k);
    }
    public static Vector3 operator *(Vector3 a,float k)=>new(a.x*k,a.y*k,a.z*k);
}
struct Quaternion {
    private System.Numerics.Quaternion q;
    public static Quaternion Euler(float x,float y,float z) => new() {
        q=System.Numerics.Quaternion.CreateFromYawPitchRoll(y*MathF.PI/180,x*MathF.PI/180,z*MathF.PI/180)
    };
    public static Vector3 operator *(Quaternion q,Vector3 v) {
        var r=System.Numerics.Vector3.Transform(new(v.x,v.y,v.z),q.q);
        return new(r.X,r.Y,r.Z);
    }
}
static class Mathf {
    public const float Rad2Deg=180f/MathF.PI;
    public static float Abs(float a)=>MathF.Abs(a);
    public static float Atan2(float y,float x)=>MathF.Atan2(y,x);
    public static float Asin(float a)=>MathF.Asin(a);
    public static float Clamp(float a,float b,float c)=>Math.Clamp(a,b,c);
    public static float DeltaAngle(float a,float b) {
        float d=(b-a)%360f; if(d<0)d+=360f; if(d>180f)d-=360f; return d;
    }
}
enum GokzMode { SimpleKz, KzTimer }
sealed class MoveData {
    public float ViewYawDelta;
    public Vector3 Velocity;
    public bool moveLeft,moveRight;
}
sealed class Surfer { public Vector3 Forward; public MoveData MoveData=new(); }
sealed class Settings { public bool prestrafe=true; }
sealed class Reference {
    private readonly Settings _settings=new();
    private readonly Surfer _surfer=new();
    private readonly GokzMode _mode=GokzMode.KzTimer;
    private readonly Vector3 _movementUp=Vector3.up;
    private Vector3 _previousViewForward;
    private bool _hasPreviousView;
    private float _preVelMod=1f, _preVelModLastChange, _elapsed;
    private int _preTickCounter;
    private const float PreVelModMax=1.104f, PreSpeedThreshold=248.9f,
        PreTickIncrement=.0009f, PreTickIncrementFast=.001f,
        PreTickDecrement=.04f, PreTickTurnDecay=.0045f;
    private const int PreTickTurnWindow=75;
    private float UpdateSimplePrestrafeModifier(bool grounded)=>throw new Exception("unexpected mode");
    // METHODS
    public bool RunCase(int kind) {
        var target=new KzTimerPrestrafe();
        float yaw=0, pitch=0;
        for(int tick=1;tick<=360;tick++) {
            bool grounded=true, left=false, right=true, forward=true;
            float delta=.4f, speed=250;
            switch(kind) {
                case 1: delta=tick<80?.4f:0; grounded=tick<105 || tick>160; break;
                case 2: delta=tick%2==0?-.5f:.5f; left=true; right=false; break;
                case 3: delta=-.4f; left=false; right=true; forward=false; break;
                case 4: delta=.4f; speed=tick%3==0?248.9f:248.8f; break;
                case 5: delta=tick%3==0?0:-.7f; left=true; right=true;
                    pitch=tick%2==0?80:-80; forward=tick%4!=0; break;
            }
            yaw+=delta;
            _surfer.Forward=Quaternion.Euler(-pitch,yaw,0)*Vector3.forward;
            var horizontal=Quaternion.Euler(0,yaw+(forward?0:180),0)*Vector3.forward;
            _surfer.MoveData.Velocity=horizontal*speed;
            _surfer.MoveData.ViewYawDelta=delta;
            _surfer.MoveData.moveLeft=left; _surfer.MoveData.moveRight=right;
            _elapsed+=1f/128f;
            float expected=UpdatePrestrafeModifier(grounded);
            float sampled=Vector3.ProjectOnPlane(_surfer.MoveData.Velocity,_movementUp).magnitude;
            bool movingForward=GetClientMovingDirection()>0;
            float actual=target.Update(grounded,MathF.Abs(delta)>.0001f,delta<0,
                left,right,sampled,movingForward,_elapsed);
            if(MathF.Abs(expected-actual)>2e-5f ||
               MathF.Abs(_preVelMod-target.StoredMultiplier)>2e-5f ||
               _preTickCounter!=target.TurnTicks) {
                Console.WriteLine($"FAIL case={kind} tick={tick} expected={expected:R} actual={actual:R} stored={_preVelMod:R}/{target.StoredMultiplier:R} counter={_preTickCounter}/{target.TurnTicks}");
                return false;
            }
            if(tick==1 || tick==74 || tick==75 || tick==105 || tick==360)
                Console.WriteLine($"case={kind} tick={tick} speed={sampled:F4} HU/s return={actual:F6} stored={target.StoredMultiplier:F6} turns={target.TurnTicks}");
        }
        return true;
    }
}
static class Program {
    static int Main() {
        for(int i=0;i<6;i++) if(!new Reference().RunCase(i)) return 1;
        Console.WriteLine("PASS 2160 source-method ticks"); return 0;
    }
}
"""
# The adapter uses Hammer units and the official KZTimer settings. Fail if the
# saved source changes those assumptions.
import re
settings_path = source.with_name("GokzModeSettings.cs")
settings = settings_path.read_text(encoding="utf-8-sig").split("default:", 1)[-1]
for label, pattern, body in (
    ("KZTimer prestrafe enabled", r"\bprestrafe\s*=\s*true", settings),
    ("KZTimer multiplier cap", r"\bpreVelModMax\s*=\s*1\.104f", settings),
    ("source tick rate", r"\bconst int TickRate\s*=\s*128\b", text),
    ("source speed threshold", r"\bPreSpeedThreshold\s*=\s*248\.9f\s*\*\s*UnitScale", text),
    ("source cap binding", r"PreVelModMax\s*=>\s*_settings\.preVelModMax", text),
):
    if not re.search(pattern, body):
        raise SystemExit(f"Source assumption changed: {label}")

out = pathlib.Path(tempfile.mkdtemp(prefix="luo-prestrafe-"))
project = ('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
           '<TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings>'
           '</PropertyGroup><ItemGroup><Compile Include="' + escape(str(candidate.resolve())) +
           '" Link="KzTimerPrestrafe.cs" /></ItemGroup></Project>')
(out / "compare.csproj").write_text(project, encoding="utf-8")
(out / "Program.cs").write_text(adapter.replace("// METHODS", methods), encoding="utf-8")
for p in (source, settings_path, candidate):
    print(f"{p}: SHA256 {hashlib.sha256(p.read_bytes()).hexdigest()}", flush=True)
print(f"Generated comparison project: {out}", flush=True)
raise SystemExit(subprocess.run(["dotnet", "run", "--project", str(out / "compare.csproj"),
                                 "-c", "Release"], check=False).returncode)
