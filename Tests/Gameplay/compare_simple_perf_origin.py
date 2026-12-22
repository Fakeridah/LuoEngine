"""Exercise the standalone SimpleKZ perf-origin trace on box and Jolt worlds."""
import argparse,hashlib,subprocess,tempfile
from pathlib import Path
from xml.sax.saxutils import escape

parser=argparse.ArgumentParser()
parser.add_argument("--unity-root",type=Path,required=True)
parser.add_argument("--game-root",type=Path,required=True)
args=parser.parse_args()
original=args.unity_root/"Assets/Ridah/RidahPlayer/Movement/GokzKzTimerMovement.cs"
target=args.game_root/"Games/LUO/Movement/SourcePlayer.cs"
text=original.read_text(encoding="utf-8-sig")
start=text.index("private void NerfRealPerfOrigin(Vector3 processingVelocity)")
end=text.index("private void GetWishValues(",start)
body=text[start:end]
for fragment in ("0.000001f","2f * UnitScale","CollisionSkin"):
    if fragment not in body: raise SystemExit("Original source assumption changed: "+fragment)
program=r"""
using System;
using System.Numerics;
using System.Reflection;
using Luo.Engine;
using Luo.Physics;
using LUO.Game.Movement;
using Luo.Gameplay.Tests;
static class Program {
    static int Main() {
        var method=typeof(SourcePlayer).GetMethod("NerfRealPerfOrigin",
            BindingFlags.Instance|BindingFlags.NonPublic) ?? throw new Exception("Missing origin method");
        int count=0; float maximum=0;
        foreach(var (name,create) in new (string,Func<IPhysicsWorld>)[] {
            ("boxes",()=>new BoxTestWorld()),("Jolt",()=>new NativePhysicsWorld()) })
        foreach(int sign in new[] {1,-1})
        foreach(bool crouched in new[] {false,true})
        foreach(float gap in new[] {.005f,.02f,.04f,.08f})
        foreach(float vertical in new[] {-2f,0f,1e-7f,1e-6f,2f}) {
            using var world=create();
            var up=Vector3.UnitY*sign;
            world.AddBody(new ColliderSpec { Kind=ShapeKind.Box, HalfExtents=new(10,.2f,10) },
                -up*.2f,Quaternion.Identity,Vector3.One,1);
            var player=new SourcePlayer(world,Vector3.Zero,Quaternion.Identity,MovementMode.SimpleKz);
            player.RestorePose(up*gap,Quaternion.Identity,Vector3.Zero,sign,crouched,crouched?1:0);
            method.Invoke(player,new object[] {up*vertical});
            float expected=vertical>=1e-6f && gap+.001f < 2f*SourcePlayer.UnitPerHu ? 0:gap;
            float error=Vector3.Distance(player.Feet,up*expected);
            maximum=MathF.Max(maximum,error);
            if (!float.IsFinite(error) || error>.0015f) {
                Console.WriteLine($"FAIL {name} sign={sign} crouched={crouched} gap={gap} vertical={vertical} feet={player.Feet} expected={expected} error={error}");
                return 1;
            }
            count++;
        }
        Console.WriteLine($"PASS {count} perf-origin cases, maximum world-unit error={maximum:G5}");
        return 0;
    }
}
"""
root=args.game_root.resolve()
with tempfile.TemporaryDirectory(prefix="luo-perf-origin-") as temp:
    out=Path(temp)
    paths=[root/"Games/LUO/LUO.Game.csproj",root/"Engine/Managed/Luo.Physics/Luo.Physics.csproj"]
    refs="".join('<ProjectReference Include="'+escape(str(p))+'" />' for p in paths)
    box=escape(str(root/"Tests/Gameplay/BoxTestWorld.cs"))
    project=('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
             '<TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable>'
             '</PropertyGroup><ItemGroup>'+refs+'<Compile Include="'+box+'" Link="BoxTestWorld.cs" />'
             '</ItemGroup></Project>')
    (out/"compare.csproj").write_text(project,encoding="utf-8")
    (out/"Program.cs").write_text(program,encoding="utf-8")
    for p in (original,target): print(p,hashlib.sha256(p.read_bytes()).hexdigest(),flush=True)
    raise SystemExit(subprocess.run(["dotnet","run","--project",str(out/"compare.csproj"),"-c","Release"]).returncode)