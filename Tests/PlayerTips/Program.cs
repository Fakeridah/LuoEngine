using Luo.Engine;
using Luo.Gameplay.Tests;
using LUO.Game;
using LUO.Game.Gameplay;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    Console.WriteLine("PASS " + message);
}

var source = PlayerTipsSettings.FirstLevel;
Check(source.ChatPrefix == "[GOKZ] " && source.IntervalSeconds == 45 && source.Tips.Length == 3,
    "pinned settings");
Check(source.Tips[0] == "Mouse-wheel up can be bound to jump for bhop timing." &&
    source.Tips[1] == "KZTimer prestrafe rewards valid A/D turns up to 276 HU/s." &&
    source.Tips[2] == "SaveLoc stores position, view angles and velocity.", "source text");
var tips = new TipScheduler();
Check(tips.Tick(44, true) == null && tips.Tick(2, false) == null && tips.Tick(0, true) == source.Tips[0],
    "disabled tips remain due");
Check(tips.Tick(44, true) == null && tips.Tick(1, true) == source.Tips[1] &&
    tips.Tick(45, true) == source.Tips[2] && tips.Tick(45, true) == source.Tips[0], "rotation");
tips.Reset();
Check(tips.Tick(45, true) == source.Tips[0], "reset");
var words = new[] { "one", "two" };
var custom = new TipScheduler(new() { ChatPrefix = "test ", IntervalSeconds = .2f, Tips = words });
words[0] = "changed";
Check(custom.ChatPrefix == "test " && custom.Tick(.5f, true) == null && custom.Tick(.5f, true) == "one" &&
    custom.Tick(1, true) == "two", "configured interval and copied text");
Check(new TipScheduler(new() { Tips = [] }).Tick(100, true) == null, "empty list");
try { _ = new TipScheduler(new() { IntervalSeconds = float.NaN }); throw new Exception("NaN accepted"); }
catch (InvalidDataException) { Console.WriteLine("PASS invalid interval"); }
try { _ = tips.Tick(-1, true); throw new Exception("negative delta accepted"); }
catch (ArgumentOutOfRangeException) { Console.WriteLine("PASS invalid delta"); }

using var world = new BoxTestWorld();
string? message = null;
var context = new GameContext { Physics = world, Level = new(), Bodies = new Dictionary<uint, uint>(), Saves = new EmptySaves(),
    RequestLevel = _ => { }, RequestExit = () => { }, Log = text => message = text };
var game = new LuoGameModule();
game.Publish(context, "test");
Check(message == "[GOKZ] test", "published prefix");

sealed class EmptySaves : ISaveStore
{
    public T? Read<T>(string key) => default;
    public void Write<T>(string key, T value) { }
}
