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
            Update();Check(module.ActivateHomeMenu(game.Context,4),"settings");
            Check(module.FocusSecondaryMenu(new(SecondaryMenuRegion.Tabs,(int)SettingsMenuTab.Controls)) &&
                module.ActivateSecondaryMenuFocus(game.Context),"controls");
            Check(module.ActivateSecondaryMenuAction(game.Context,SecondaryMenuAction.SettingsBindings),"bindings");
            Update();Check(View().Kind==SecondaryMenuKind.Bindings,"binding screen");
            Check(module.SetSecondaryMenuScroll(0),"reset list");Update();
            Wheel(-120);Wheel(-120);Update();float list=View().ScrollOffset;
            Check(module.FocusSecondaryMenu(new(SecondaryMenuRegion.Rows,0)) && module.ActivateSecondaryMenuFocus(game.Context),"open choice");
            Update();Check(View().Choice is { MaxScroll: > 300 },"long choice");
            Wheel(-120);Update();float first=View().Choice!.ScrollOffset;
            Wheel(-120);Update();float second=View().Choice!.ScrollOffset;
            Wheel(-120);Wheel(-120);Update();float burst=View().Choice!.ScrollOffset;
            Wheel(120);Update();float reverse=View().Choice!.ScrollOffset;
            Wheel(1200);Update();float top=View().Choice!.ScrollOffset;
            Wheel(-12000);Update();float bottom=View().Choice!.ScrollOffset,max=View().Choice!.MaxScroll;
            Wheel(-120);Update();float bounded=View().Choice!.ScrollOffset;
            var result=new { mode=args[1],list,first,second,burst,reverse,top,bottom,max,bounded };
            Console.WriteLine(JsonSerializer.Serialize(result));
            if(candidate) Check(list==200 && first==100 && second==200 && burst==400 && reverse==300 &&
                top==0 && bottom==max && bounded==max,"candidate scroll sequence");
            else Check(list==100 && first==100 && second==100 && burst==100,"baseline reproduction");
            return 0;
        }
        catch(Exception e) { Console.Error.WriteLine(e);return 1; }
    }
}
