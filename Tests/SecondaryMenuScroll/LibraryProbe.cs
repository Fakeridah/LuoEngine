using System.Numerics;
using System.Reflection;
using System.Text.Json;
using Luo.Engine;
using Luo.Runtime;
using LUO.Game;
using LUO.Game.Gameplay;

sealed class MemorySaves : ISaveStore
{
    readonly Dictionary<string,string> data=new();
    public T? Read<T>(string key)=>data.TryGetValue(key,out var s)?JsonSerializer.Deserialize<T>(s,LuoJson.Options):default;
    public void Write<T>(string key,T value)=>data[key]=JsonSerializer.Serialize(value,LuoJson.Options);
}
static class Program
{
    static void Check(bool ok,string label) { if(!ok) throw new Exception(label); }
    static int Main(string[] args)
    {
        try
        {
            string package=Path.GetFullPath(args[0]);bool candidate=args[1]=="candidate";
            var saves=new MemorySaves();saves.Write("luo.settings.v1",new GameSettings { MasterVolume=0 });
            var project=ProjectFile.Open(Path.Combine(package,"Games","LUO","LUO.luoproject"));
            using var game=new GameSession(project,saves:saves,log:_=>{});
            var module=(LuoGameModule)typeof(GameSession).GetField("module",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(game)!;
            var p=new ScreenPresentation { Width=1280,Height=720,MeasureText=(s,z,_,_)=>s.Length*z*.5f };
            void Update() { p.Reset();game.Context.Presentation=p;game.Update(.01f); }
            SecondaryMenuView View()=>module.BuildSecondaryMenuView((s,z)=>s.Length*z*.5f)!;
            void Wheel(int delta) { Check(p.PointerWheel!=null,"wheel callback");p.PointerWheel!(Vector2.Zero,delta); }
            Update();game.Command("level-records");Update();
            Check(View().Kind==SecondaryMenuKind.Records,"records screen");
            Check(module.FocusSecondaryMenu(new(SecondaryMenuRegion.Rows,0)) &&
                module.ActivateSecondaryMenuFocus(game.Context),"open record categories");
            Update();Check(View().Choice is { MaxScroll: > 300 },"long category choice");
            Wheel(-120);Update();float first=View().Choice!.ScrollOffset;
            Wheel(-120);Update();float second=View().Choice!.ScrollOffset;
            Wheel(-120);Wheel(-120);Update();float burst=View().Choice!.ScrollOffset;
            Wheel(120);Update();float reverse=View().Choice!.ScrollOffset;
            var result=new { mode=args[1],first,second,burst,reverse };
            Console.WriteLine(JsonSerializer.Serialize(result));
            if(candidate) Check(first==100 && second==200 && burst==400 && reverse==300,"candidate library sequence");
            else Check(first==100 && second==100 && burst==100,"baseline library reproduction");
            return 0;
        }
        catch(Exception e) { Console.Error.WriteLine(e);return 1; }
    }
}
