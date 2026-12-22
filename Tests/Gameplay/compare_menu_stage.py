"""Compare the original responsive menu stage with the standalone stage."""
import argparse
import hashlib
from pathlib import Path
import re
import subprocess
import tempfile
from xml.sax.saxutils import escape

parser=argparse.ArgumentParser()
parser.add_argument("--unity-root",type=Path,required=True)
parser.add_argument("--game-root",type=Path,required=True)
args=parser.parse_args()
source=args.unity_root/"Assets/Ridah/GameFramework/UI/Menu/Scripts/LuoApprovedMenuView.cs"
target=args.game_root/"Games/LUO/Gameplay/MenuArtwork.cs"
text=source.read_text(encoding="utf-8-sig")
match=re.search(r"public static readonly Vector2 DesignSize = new Vector2\(\s*\d+\s*,\s*\d+\s*\);",text)
if not match: raise SystemExit("Original design size changed")
start=text.index("private void FitStage()")
opening=text.index("{",start)
depth=1
end=opening+1
while depth and end<len(text):
    depth+=(text[end]=="{")-(text[end]=="}")
    end+=1
if depth: raise SystemExit("Unclosed original method")
method=text[start:end]
program=r"""
using System;
using System.Numerics;
using LUO.Game.Gameplay;
namespace Original {
    struct Vector2 {
        public float x,y;
        public Vector2(float x,float y) { this.x=x; this.y=y; }
        public static Vector2 zero=>new(0,0);
    }
    struct Vector3 {
        public float x,y,z;
        public static Vector3 one=>new() {x=1,y=1,z=1};
        public static Vector3 operator *(Vector3 v,float s)=>new() {x=v.x*s,y=v.y*s,z=v.z*s};
    }
    struct Rect { public float width,height; }
    sealed class RectTransform {
        public Rect rect;
        public Vector2 anchorMin,anchorMax,pivot,sizeDelta,anchoredPosition;
        public Vector3 localScale;
    }
    static class Mathf { public static float Min(float x,float y)=>MathF.Min(x,y); }
    sealed class Bleed { public void RefreshGeometry() {} }
    sealed class View {
        // DESIGN
        readonly object transform;
        readonly RectTransform stage=new();
        readonly Bleed artworkBleed=null;
        public View(float width,float height) {
            transform=new RectTransform { rect=new Rect { width=width,height=height } };
        }
        public (System.Numerics.Vector4 rect,float pixelsPerUnit) Measure(int w,int h,float canvasScale) {
            FitStage();
            float unit=stage.localScale.x*canvasScale;
            float sw=DesignSize.x*unit/w, sh=DesignSize.y*unit/h;
            if (stage.pivot.x!=.5f || stage.pivot.y!=.5f ||
                stage.anchoredPosition.x!=0 || stage.anchoredPosition.y!=0)
                throw new Exception("Stage alignment changed");
            return (new((1-sw)*.5f,(1-sh)*.5f,sw,sh),unit);
        }
        // METHOD
    }
}
static class Program {
    static float Difference(Vector4 a,Vector4 b) {
        Vector4 d=Vector4.Abs(a-b);
        return MathF.Max(MathF.Max(d.X,d.Y),MathF.Max(d.Z,d.W));
    }
    static int Main() {
        (int w,int h)[] sizes=[(640,480),(800,600),(1024,768),(1280,720),
            (1366,768),(1600,900),(1920,1080),(2560,1440),(3840,2160),
            (2560,1080),(3440,1440),(5120,1440),(1920,1200),(2560,1600),
            (1080,1920),(900,900),(320,200)];
        Vector4[] design=[new(315,34,790,68),new(1240,40,376,45),
            new(75,244,704,514),new(64,847,1548,62),new(859,237,746,560),
            new(72,44,160,54),new(836,210,1.5f,431)];
        float maxNorm=0,maxPixel=0,maxInverse=0;
        int count=0;
        foreach(var (w,h) in sizes)
        foreach(float canvasScale in new[] {1f,h/1080f,w/1920f}) {
            var original=new Original.View(w/canvasScale,h/canvasScale);
            var (reference,unit)=original.Measure(w,h,canvasScale);
            var stage=MenuArtwork.FitStage(w,h);
            float stageError=Difference(reference,stage);
            maxNorm=MathF.Max(maxNorm,stageError);
            foreach(var rect in design) {
                var actual=MenuArtwork.StageRect(stage,rect);
                var expected=new Vector4(reference.X+rect.X*unit/w,reference.Y+rect.Y*unit/h,
                    rect.Z*unit/w,rect.W*unit/h);
                float error=Difference(actual,expected);
                maxNorm=MathF.Max(maxNorm,error);
                maxPixel=MathF.Max(maxPixel,error*Math.Max(w,h));
                var pointer=new Vector2(expected.X+expected.Z*.5f,expected.Y+expected.W*.5f);
                var local=new Vector2((pointer.X-stage.X)/stage.Z*MenuArtwork.DesignWidth,
                    (pointer.Y-stage.Y)/stage.W*MenuArtwork.DesignHeight);
                float inverse=Vector2.Distance(local,new(rect.X+rect.Z*.5f,rect.Y+rect.W*.5f));
                maxInverse=MathF.Max(maxInverse,inverse);
                if (!float.IsFinite(error) || error>3e-6f || !float.IsFinite(inverse) || inverse>.003f)
                    throw new Exception($"Mismatch {w}x{h} scale={canvasScale} error={error} inverse={inverse}");
                count++;
            }
            if (stageError>3e-6f) throw new Exception($"Stage mismatch {w}x{h}");
        }
        Console.WriteLine($"PASS {sizes.Length} resolutions, 3 canvas scales, {count} rectangles; "+
            $"max normalized error={maxNorm:G5}, pixel bound={maxPixel:G5}, inverse design error={maxInverse:G5}");
        return 0;
    }
}
"""
program=program.replace("// DESIGN",match[0]).replace("// METHOD",method)
with tempfile.TemporaryDirectory(prefix="luo-menu-stage-") as temp:
    root=Path(temp)
    project=(f'<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
             f'<TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings>'
             f'</PropertyGroup><ItemGroup><ProjectReference Include="'
             +escape(str((args.game_root/"Games/LUO/LUO.Game.csproj").resolve()))
             +'" /></ItemGroup></Project>')
    (root/"compare.csproj").write_text(project,encoding="utf-8")
    (root/"Program.cs").write_text(program,encoding="utf-8")
    for p in (source,target): print(p,hashlib.sha256(p.read_bytes()).hexdigest(),flush=True)
    raise SystemExit(subprocess.run(["dotnet","run","--project",str(root/"compare.csproj"),"-c","Release"]).returncode)