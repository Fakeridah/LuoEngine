"""Compare Unity's SimpleKZ prestrafe method with SourcePlayer's actual method.

Compiles extracted methods with a minimal Unity math adapter. It tests rule
state with supplied inputs, without running Unity or the player input pipeline.
Requires Python 3 and .NET 8.
"""
import argparse
import hashlib
import pathlib
import re
import subprocess
import tempfile
from xml.sax.saxutils import escape

parser = argparse.ArgumentParser()
parser.add_argument("--unity-root", required=True, type=pathlib.Path)
parser.add_argument("--game-root", type=pathlib.Path,
                    default=pathlib.Path(__file__).resolve().parents[2])
args = parser.parse_args()
source = args.unity_root / "Assets/Ridah/RidahPlayer/Movement/GokzKzTimerMovement.cs"
settings = source.with_name("GokzModeSettings.cs")
candidate = args.game_root / "Games/LUO/Movement/SourcePlayer.cs"
kztimer = candidate.with_name("KzTimerPrestrafe.cs")
original = source.read_text(encoding="utf-8-sig")
target = candidate.read_text(encoding="utf-8-sig")
config = settings.read_text(encoding="utf-8-sig").split("case GokzMode.SimpleKz:", 1)[1].split("default:", 1)[0]

for name, value in {
    "SimpleMaxRewardTurnRate": "0.703125f", "SimpleMaxTurnRateDecrement": "0.015625f",
    "SimpleSpeedMax": "26.54321f", "SimpleSpeedIncrement": "0.35f",
    "SimpleSpeedDecrementMidair": "0.2824f", "SimpleGraceTicks": "3",
}.items():
    if not re.search(r"\b" + name + r"\s*=\s*" + re.escape(value) + r"\s*;", original):
        raise SystemExit("Unity constant changed: " + name)
for pattern in (r"\bprestrafe\s*=\s*true", r"\bmaxSpeed\s*=\s*250f"):
    if not re.search(pattern, config):
        raise SystemExit("SimpleKZ setting changed: " + pattern)

def method(text, signature):
    start = text.index(signature)
    opening = text.index("{", start)
    depth = 1
    for pos in range(opening + 1, len(text)):
        if text[pos] == "{":
            depth += 1
        elif text[pos] == "}":
            depth -= 1
            if depth == 0:
                return text[start:pos + 1]
    raise ValueError("Unclosed method: " + signature)

reference_methods = "\n".join(method(original, sig) for sig in (
    "private float UpdateSimplePrestrafeModifier(bool grounded)",
    "private static float CalculateSimplePrestrafeReward(",
))
target_method = method(target, "private void UpdatePrestrafe(")
adapter = r"""
using System;
namespace UnityMath {
    struct Vector3 {
        public float x,y,z;
        public Vector3(float x,float y,float z) { this.x=x; this.y=y; this.z=z; }
        public static Vector3 up => new(0,1,0);
        public float magnitude => MathF.Sqrt(x*x+y*y+z*z);
        public static Vector3 ProjectOnPlane(Vector3 v, Vector3 n) {
            float d=n.x*n.x+n.y*n.y+n.z*n.z;
            if(d<1e-8f)return v;
            float k=(v.x*n.x+v.y*n.y+v.z*n.z)/d;
            return new(v.x-n.x*k,v.y-n.y*k,v.z-n.z*k);
        }
    }
    static class Mathf {
        public static float Min(float a,float b)=>MathF.Min(a,b);
        public static float Max(float a,float b)=>MathF.Max(a,b);
        public static float Abs(float a)=>MathF.Abs(a);
        public static float Clamp01(float a)=>Math.Clamp(a,0,1);
    }
    sealed class MoveData {
        public Vector3 Velocity;
        public float ViewYawDelta;
        public bool moveForward,moveBack,moveLeft,moveRight;
    }
    sealed class Surfer { public MoveData MoveData=new(); }
    sealed class Reference {
        const float UnitScale=1f/52.4934383202f, SpeedNormal=250f*UnitScale;
        const float SimpleMaxRewardTurnRate=.703125f, SimpleMaxTurnRateDecrement=.015625f,
            SimpleSpeedMax=26.54321f, SimpleSpeedIncrement=.35f, SimpleSpeedDecrementMidair=.2824f;
        const int SimpleGraceTicks=3;
        readonly Surfer _surfer=new();
        readonly Vector3 _movementUp=Vector3.up;
        float _preVelMod=1, _simpleBonusSpeed, _simpleTurnRate;
        int _simpleTicksSinceIncrement;
        bool _simpleTurningLeft;
        public (float,float,float,int,bool) Tick(bool ground,float speed,float vertical,
            float delta,float x,float y) {
            var m=_surfer.MoveData;
            m.Velocity=new Vector3(0,vertical,speed);
            m.ViewYawDelta=delta;
            m.moveLeft=x<0; m.moveRight=x>0; m.moveForward=y>0; m.moveBack=y<0;
            float result=UpdateSimplePrestrafeModifier(ground);
            return (result,_simpleBonusSpeed,_simpleTurnRate,_simpleTicksSinceIncrement,_simpleTurningLeft);
        }
        // REFERENCE
    }
}
namespace Target {
    using System.Numerics;
    using LUO.Game.Movement;
    enum MovementMode { Vanilla, SimpleKz, KzTimer }
    readonly record struct InputState(Vector2 Look);
    sealed class Player {
        const float UnitPerHu=1f/52.4934383202f, HuPerUnit=52.4934383202f;
        MovementMode Mode=MovementMode.SimpleKz;
        bool Grounded;
        float pre=1, simpleBonus, simpleTurnRate, pitch=0, yaw=0, movementTime=0, ViewYawDeltaDegrees;
        int simpleTicks, gravitySign=1;
        bool simpleLeft;
        Vector3 Velocity;
        Vector3 Up=>Vector3.UnitY;
        readonly KzTimerPrestrafe kzPrestrafe=new();
        Vector3 ProjectHorizontal(Vector3 v)=>v-Up*Vector3.Dot(v,Up);
        public (float,float,float,int,bool) Tick(bool ground,float speed,float vertical,
            float delta,float x,float y) {
            Grounded=ground;
            Velocity=new Vector3(0,vertical,speed);
            var input=new InputState(new Vector2(delta*MathF.PI/180f,0));
            ViewYawDeltaDegrees=delta;
            UpdatePrestrafe(new Vector2(x,y));
            return (pre,simpleBonus,simpleTurnRate,simpleTicks,simpleLeft);
        }
        // TARGET
    }
}
static class Program {
    static int Main() {
        for(int kind=0;kind<8;kind++) {
            var source=new UnityMath.Reference(); var target=new Target.Player();
            for(int tick=1;tick<=512;tick++) {
                bool ground=true;
                float speed=250f/52.4934383202f, vertical=0, delta=.4f, x=1, y=0;
                switch(kind) {
                    case 1: delta=tick%5==0?0:.5f; break;
                    case 2: delta=tick%23<12?.7f:-.7f; x=0; y=1; break;
                    case 3: ground=tick%80<36; vertical=3; break;
                    case 4: delta=tick%8==0?0:-.3f; x=0; y=0; break;
                    case 5: speed=tick%31<7?0:(tick%2==0?90:310)/52.4934383202f; break;
                    case 6: x=0; y=tick%2==0?-1:1; delta=-1.3f; break;
                    case 7: x=.25f; y=.5f; speed=100/52.4934383202f;
                        delta=tick%3==0?.02f:-.02f; break;
                }
                var a=source.Tick(ground,speed,vertical,delta,x,y);
                var b=target.Tick(ground,speed,vertical,delta,x,y);
                if(MathF.Abs(a.Item1-b.Item1)>4e-5f || MathF.Abs(a.Item2-b.Item2)>4e-5f ||
                   MathF.Abs(a.Item3-b.Item3)>4e-5f || a.Item4!=b.Item4 || a.Item5!=b.Item5) {
                    Console.WriteLine($"FAIL case={kind} tick={tick} source={a} target={b}");
                    return 1;
                }
                if(tick==1 || tick==3 || tick==4 || tick==128 || tick==512)
                    Console.WriteLine($"case={kind} tick={tick} speed={speed*52.4934383202f:F3} HU/s multiplier={b.Item1:F6} turns={b.Item3:F6}");
            }
        }
        Console.WriteLine("PASS 4096 SimpleKZ source-method ticks"); return 0;
    }
}
"""
out = pathlib.Path(tempfile.mkdtemp(prefix="luo-simple-prestrafe-"))
project = ('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
           '<TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings>'
           '</PropertyGroup><ItemGroup><Compile Include="' + escape(str(kztimer.resolve())) +
           '" Link="KzTimerPrestrafe.cs" /></ItemGroup></Project>')
(out / "compare.csproj").write_text(project, encoding="utf-8")
(out / "Program.cs").write_text(adapter.replace("// REFERENCE", reference_methods)
                               .replace("// TARGET", target_method), encoding="utf-8")
for path in (source, settings, candidate, kztimer):
    print(f"{path}: SHA256 {hashlib.sha256(path.read_bytes()).hexdigest()}", flush=True)
print(f"Generated comparison project: {out}", flush=True)
raise SystemExit(subprocess.run(["dotnet", "run", "--project", str(out / "compare.csproj"),
                                 "-c", "Release"], check=False).returncode)
