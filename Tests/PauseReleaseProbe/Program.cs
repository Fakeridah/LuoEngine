using Luo.Engine;
using Luo.Physics;
using Luo.Runtime;
using LUO.Game;
using LUO.Game.Gameplay;

if (args.Length != 1) throw new ArgumentException("Expected packaged project path.");
var project = ProjectFile.Open(args[0]);
var level = project.ReadLevel(LuoGameModule.FirstLevel);
using var world = new NativePhysicsWorld();
world.SetLayerCollisionMatrix(project.Data.LayerTags.CollisionMasks);
var bodies = new Dictionary<uint, uint>();
foreach (var obj in level.Objects)
    if (obj.Collider is { Kind: not ShapeKind.None } collider)
        bodies.Add(obj.Id, world.AddBody(collider, obj.Position, obj.Rotation, obj.Scale, obj.Id));

var requests = new List<string>();
var context = new GameContext
{
    Physics = world, Level = level, LayerTags = project.Data.LayerTags, Bodies = bodies,
    AvailableLevelIds = project.Data.Levels.Keys.ToHashSet(StringComparer.Ordinal), Saves = new MemorySaves(),
    RequestLevel = requests.Add, RequestExit = () => throw new InvalidOperationException("Unexpected exit."),
    Log = Console.WriteLine
};
static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    Console.WriteLine("PASS " + message);
}
static SecondaryMenuKind? Menu(LuoGameModule game) =>
    game.BuildSecondaryMenuView((text, size) => text.Length * size * .6f)?.Kind;
void Click(string label) => context.Overlay.Buttons.Single(b => b.Text == label).Action();

var game = new LuoGameModule();
game.Initialize(context);
try
{
    Require(game.Player != null, "first level initialized");
    game.Command(context, "pause");
    Require(Menu(game) == SecondaryMenuKind.Pause, "pause menu");
    Require(game.ActivateSecondaryMenuAction(context, SecondaryMenuAction.Resume) &&
        Menu(game) == null, "resume returns to play");
    game.Command(context, "pause");
    Require(game.ActivateSecondaryMenuAction(context, SecondaryMenuAction.Restart) &&
        requests.Count == 0, "restart waits for confirmation");
    Click("取消");
    Require(Menu(game) == SecondaryMenuKind.Pause && requests.Count == 0, "cancel restart");
    Require(game.ActivateSecondaryMenuAction(context, SecondaryMenuAction.Chapters) &&
        requests.Count == 0, "chapters waits for confirmation");
    game.Command(context, "pause");
    Require(Menu(game) == SecondaryMenuKind.Pause && requests.Count == 0, "cancel chapters");
    Require(game.ActivateSecondaryMenuAction(context, SecondaryMenuAction.Chapters), "reopen chapters confirmation");
    Click("确认");
    Require(requests.SequenceEqual(new[] { LuoGameModule.MenuLevel }), "confirm chapters requests menu");
}
finally { game.Shutdown(context); }

using (var session = new GameSession(project, LuoGameModule.FirstLevel, new MemorySaves(), Console.WriteLine))
{
    void SessionClick(string label) => session.Context.Overlay.Buttons.Single(b => b.Text == label).Action();
    session.Command("pause");
    SessionClick("重新开始");
    var previousContext = session.Context;
    Require(!session.ApplyPendingLevel(), "restart waits for confirmation");
    SessionClick("确认");
    Require(session.ApplyPendingLevel() && session.Context.Level.Id == LuoGameModule.FirstLevel &&
        !ReferenceEquals(previousContext, session.Context), "restart loads a new first-level session");
    session.Command("pause");
    SessionClick("章节目录");
    Require(!session.ApplyPendingLevel(), "chapter transition waits for confirmation");
    SessionClick("确认");
    Require(session.ApplyPendingLevel() && session.Context.Level.Id == LuoGameModule.MenuLevel,
        "chapter transition loads menu");
    Require(session.Context.Overlay.Title == "关卡选择", "chapter browser opens after module reload");
}

sealed class MemorySaves : ISaveStore
{
    private readonly Dictionary<string, object?> values = new();
    public T? Read<T>(string key) => values.TryGetValue(key, out var value) && value is T typed ? typed : default;
    public void Write<T>(string key, T value) => values[key] = value;
}
