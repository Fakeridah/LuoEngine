using System.Text.Json;
using Luo.Engine;
using Luo.Runtime;

internal static class Program
{
    sealed class Saves : ISaveStore
    {
        public T? Read<T>(string key) => default;
        public void Write<T>(string key,T value) { }
    }
    static int Main(string[] args)
    {
        if(args.Length!=2) return 2;
        using var game=new GameSession(ProjectFile.Open(args[0]),"luo.first-level",new Saves(),_=>{});
        game.Update(0);
        var camera=game.Context.Camera; var p=camera.Position; var q=camera.Rotation;
        var pose=new {level=game.Context.Level.Id,position=new {x=p.X,y=p.Y,z=p.Z},
            rotation=new {x=q.X,y=q.Y,z=q.Z,w=q.W},verticalFov=camera.VerticalFov,
            near=camera.Near,far=camera.Far};
        File.WriteAllText(args[1],JsonSerializer.Serialize(pose,new JsonSerializerOptions {WriteIndented=true}));
        return 0;
    }
}
