using System.Reflection;
using Luo.Engine;
using Luo.Gameplay.Tests;
using LUO.Game;
using LUO.Game.Gameplay;

static void Check(bool condition, string name)
{
    if (!condition) throw new Exception(name);
    Console.WriteLine("PASS " + name);
}

Check(PlayerFeatureSettings.FirstLevel.AutoFinishLocalRuntime, "first-level automatic finish enabled");
foreach (bool enabled in new[] { true, false })
{
    using var world = new BoxTestWorld();
    var context = new GameContext { Physics = world, Level = new() { Id = LuoGameModule.FirstLevel },
        Bodies = new Dictionary<uint, uint>(), Saves = new EmptySaves(), RequestLevel = _ => { },
        RequestExit = () => { }, Log = _ => { } };
    var game = new LuoGameModule(new PlayerFeatureSettings { AutoFinishLocalRuntime = enabled });
    game.Initialize(context);
    try
    {
        var events = new List<string>();
        game.Race.RacerFinished += f => events.Add(f.Racer);
        game.Race.Ended += () => events.Add("end");
        game.Race.Begin(); game.Race.Tick(.5f);
        game.Run.Start(0); game.Run.Tick(.5f); game.Run.Finish();
        var finish = typeof(LuoGameModule).GetMethod("FinishRun", BindingFlags.Instance | BindingFlags.NonPublic)!;
        finish.Invoke(game, [context]);
        Check(game.Race.Active == !enabled && game.Race.Finishes.Count == (enabled ? 1 : 0), "automatic finish " + enabled);
        Check(events.SequenceEqual(enabled ? new[] { "local", "end" } : Array.Empty<string>()), "event order " + enabled);
        if (!enabled)
        {
            game.Command(context, "race-finish");
            Check(!game.Race.Active && game.Race.Finishes.Single().Racer == RaceSession.LocalRacer,
                "manual finish remains available");
        }
    }
    finally { game.Shutdown(context); }
}

sealed class EmptySaves : ISaveStore
{
    public T? Read<T>(string key) => default;
    public void Write<T>(string key, T value) { }
}
