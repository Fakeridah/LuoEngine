"""Compare saved Unity movement math to the actual independent movement code.

Compiles extracted methods and small Unity vector adapters in a temporary .NET
project. Tests isolated formulas at unit surface friction, without collision or
the input pipeline. Requires Python 3 and .NET 8.
"""
from __future__ import annotations

import argparse
import hashlib
from pathlib import Path
import subprocess
import tempfile


def block(source: str, signature: str) -> str:
    start = source.index(signature)
    opening = source.index("{", start)
    depth = 1
    for pos in range(opening + 1, len(source)):
        if source[pos] == "{":
            depth += 1
        elif source[pos] == "}":
            depth -= 1
            if depth == 0:
                return source[start:pos + 1]
    raise ValueError("Unclosed block: " + signature)


def fragment(source: str, start: str, end: str, offset: int = 0) -> str:
    first = source.index(start, offset)
    return source[first:source.index(end, first)]


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--unity-root", type=Path, required=True)
    parser.add_argument("--game-root", type=Path, default=Path(__file__).resolve().parents[2])
    args = parser.parse_args()
    source_path = args.unity_root / "Assets/Ridah/RidahPlayer/Movement/GokzMovementRules.cs"
    target_path = args.game_root / "Games/LUO/Movement/SourcePlayer.cs"
    source = source_path.read_text(encoding="utf-8-sig")
    target = target_path.read_text(encoding="utf-8-sig")
    # The isolated source comparison supplies unit surface friction.
    target = target.replace("groundSurface.Friction", "SurfaceFriction")
    step = target.index("hasWalkMovedSinceLastJump = true;\n            var horizontal = ProjectHorizontal(velocity);")
    swim = target.index("private void Swim(")
    reference = "\n".join(block(source, signature) for signature in (
        "public static Vector3 ApplyFriction(",
        "public static Vector3 ApplyWaterFriction(",
        "public static Vector3 AccelerateCsGo(",
        "public static Vector3 AirAccelerate(",
        "public static Vector3 AccelerateWater(",
    ))
    code = ADAPTER.replace("// REFERENCE_METHODS", reference)
    code = code.replace("// TARGET_GROUND", block(target, "private static Vector3 Accelerate("))
    code = code.replace("// TARGET_FRICTION", fragment(target, "float speed = horizontal.Length();",
                                                        "horizontal = CheckVelocity(horizontal);", step))
    code = code.replace("// TARGET_AIR", block(target[target.index("float maxWish =", step):],
                                               "if (wish.LengthSquared() > 1e-8f)"))
    code = code.replace("// TARGET_WATER_FRICTION", fragment(target, "float speed = velocity.Length();",
                                                              "velocity = CheckVelocity(velocity);", swim))
    code = code.replace("// TARGET_WATER_ACCEL", fragment(target,
        "if (wish.LengthSquared() > 1e-8f && wishLength >= .1f / HuPerUnit && wishLength > velocity.Length())", ";", swim) + ";")
    with tempfile.TemporaryDirectory(prefix="luo-acceleration-") as directory:
        root = Path(directory)
        (root / "Compare.csproj").write_text(
            '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
            '<TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings>'
            '</PropertyGroup></Project>', encoding="utf-8")
        (root / "Program.cs").write_text(code, encoding="utf-8")
        for path in (source_path, target_path):
            print(path.name, hashlib.sha256(path.read_bytes()).hexdigest(), flush=True)
        subprocess.run(["dotnet", "run", "--project", str(root / "Compare.csproj"), "-c", "Release"],
                       check=True)


ADAPTER = r"""
using System;
using N = System.Numerics.Vector3;
namespace Unity {
    public struct Vector3 {
        public float x,y,z;
        public Vector3(float a,float b,float c) { x=a;y=b;z=c; }
        public float sqrMagnitude => x*x+y*y+z*z;
        public float magnitude => MathF.Sqrt(sqrMagnitude);
        public static float Dot(Vector3 a,Vector3 b) => a.x*b.x+a.y*b.y+a.z*b.z;
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator *(Vector3 a,float b)=>new(a.x*b,a.y*b,a.z*b);
        public static Vector3 zero => new(0,0,0);
    }
    public static class Mathf {
        public static float Max(float a,float b)=>MathF.Max(a,b);
        public static float Min(float a,float b)=>MathF.Min(a,b);
        public static float Clamp01(float a)=>Math.Clamp(a,0,1);
    }
    public static class Rules {
        public const float SpeedNormalHu=250f,HammerUnitsPerUnityUnit=52.4934383202f,TickInterval=1f/128f;
        // REFERENCE_METHODS
    }
}
namespace Target {
    using System.Numerics;
    public enum MovementMode { Vanilla, SimpleKz, KzTimer }
    public static class Player {
        public static float SurfaceFriction = 1f;
        const float HuPerUnit=52.4934383202f, UnitPerHu=1f/HuPerUnit;
        // TARGET_GROUND
        public static Vector3 Ground(Vector3 velocity,Vector3 wish,float speed,float acceleration,
                                     float scale,bool walking,float dt) =>
            Accelerate(velocity,wish,speed,acceleration*SurfaceFriction,MathF.Max(250f*UnitPerHu,speed)*scale,walking,dt);
        public static Vector3 Friction(Vector3 horizontal,MovementMode Mode,float dt) {
            // TARGET_FRICTION
            return horizontal;
        }
        public static Vector3 Air(Vector3 velocity,Vector3 wish,float wishSpeed,MovementMode Mode,float dt) {
            // TARGET_AIR
            return velocity;
        }
        public static Vector3 WaterFriction(Vector3 velocity,MovementMode Mode,float dt) {
            // TARGET_WATER_FRICTION
            return velocity;
        }
        public static Vector3 WaterAccel(Vector3 velocity,Vector3 wish,float wishLength,float dt) {
            // TARGET_WATER_ACCEL
            return velocity;
        }
    }
}
public static class Program {
    static Unity.Vector3 U(N v)=>new(v.X,v.Y,v.Z);
    static N V(Unity.Vector3 v)=>new(v.x,v.y,v.z);
    static float Check(string name,int sample,N a,N b,float tolerance=0.00002f) {
        float error=N.Distance(a,b);
        if (!float.IsFinite(error) || error>tolerance)
            throw new Exception($"{name} sample={sample} source={a} target={b} error={error}");
        return error;
    }
    public static int Main() {
        try { return Run(); } catch(Exception e) { Console.Error.WriteLine(e.Message); return 1; }
    }
    public static int Run() {
        var random=new Random(31288);
        float ground=0,friction=0,air=0,waterFriction=0,waterAccel=0;
        const float unit=1f/52.4934383202f, dt=1f/128f;
        for (int i=0;i<8192;i++) {
            var mode=(Target.MovementMode)(i%3);
            float surface=new float[] { 0f,.0001f,.05f,.25f,.5f,1f,1.5f,3f,20f }[(i/3)%9];
            Target.Player.SurfaceFriction=surface;
            float angle=(float)(random.NextDouble()*Math.PI*2);
            var wish=new N(MathF.Cos(angle),0,MathF.Sin(angle));
            if(i%17==0) wish=N.Zero;
            var velocity=new N((float)(random.NextDouble()*900-450)*unit,0,
                               (float)(random.NextDouble()*900-450)*unit);
            float speed=(float)random.NextDouble()*310*unit;
            bool walking=i%4==0, duck=i%4==1;
            float scale=duck ? .34f : walking ? .52f : 1f;
            float accel=mode==Target.MovementMode.Vanilla?5.5f:6.5f;
            float frictionValue=mode==Target.MovementMode.KzTimer?5f:5.2f;
            float airAccel=mode==Target.MovementMode.Vanilla?12f:100f;
            var g=Unity.Rules.AccelerateCsGo(U(velocity),U(wish),speed,accel,surface,scale,dt,walking,duck);
            ground=MathF.Max(ground,Check("ground",i,V(g),Target.Player.Ground(velocity,wish,speed,accel,scale,walking,dt)));
            var f=Unity.Rules.ApplyFriction(U(velocity),80*unit,frictionValue,surface,dt);
            friction=MathF.Max(friction,Check("friction",i,V(f),Target.Player.Friction(velocity,mode,dt)));
            var airVelocity=velocity+new N(0,(float)(random.NextDouble()*14-7),0);
            var a=Unity.Rules.AirAccelerate(U(airVelocity),U(wish),speed,airAccel,30*unit,surface,dt);
            air=MathF.Max(air,Check("air",i,V(a),Target.Player.Air(airVelocity,wish,speed,mode,dt)));
            var waterVelocity=velocity+new N(0,(float)(random.NextDouble()*14-7),0);
            var waterWish=i%17==0 ? N.Zero : N.Normalize(new N(wish.X,(float)(random.NextDouble()*2-1),wish.Z));
            var wf=Unity.Rules.ApplyWaterFriction(U(waterVelocity),frictionValue,surface,dt);
            waterFriction=MathF.Max(waterFriction,Check("water friction",i,V(wf),Target.Player.WaterFriction(waterVelocity,mode,dt)));
            float waterSpeed=speed*.8f;
            var wa=Unity.Rules.AccelerateWater(U(waterVelocity),U(waterWish),waterSpeed,10,surface,dt);
            waterAccel=MathF.Max(waterAccel,Check("water acceleration",i,V(wa),Target.Player.WaterAccel(waterVelocity,waterWish,waterSpeed,dt)));
        }
        Target.Player.SurfaceFriction=1f;
        foreach(float speedHu in new[] { 0f,.01f,.099f,.1f,.101f,.2f,79f,80f }) {
            var v=new N(0,0,speedHu*unit);
            var mode=Target.MovementMode.KzTimer;
            var f=Unity.Rules.ApplyFriction(U(v),80*unit,5,1,dt);
            friction=MathF.Max(friction,Check("friction boundary "+speedHu,0,V(f),Target.Player.Friction(v,mode,dt)));
            var wf=Unity.Rules.ApplyWaterFriction(U(v),5,1,dt);
            waterFriction=MathF.Max(waterFriction,Check("water friction boundary "+speedHu,0,V(wf),Target.Player.WaterFriction(v,mode,dt)));
            var wa=Unity.Rules.AccelerateWater(U(N.Zero),U(N.UnitZ),speedHu*unit,10,1,dt);
            waterAccel=MathF.Max(waterAccel,Check("water acceleration boundary "+speedHu,0,V(wa),Target.Player.WaterAccel(N.Zero,N.UnitZ,speedHu*unit,dt),0.00000001f));
        }
        Console.WriteLine($"8192 samples per rule across 9 surface factors plus boundary cases; max world-unit errors ground={ground:G4} friction={friction:G4} air={air:G4} waterFriction={waterFriction:G4} waterAccel={waterAccel:G4}");
        return 0;
    }
}
"""


if __name__ == "__main__":
    main()
