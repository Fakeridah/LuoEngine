using System.Numerics;
using Luo.Engine;
using LUO.Game.Gameplay;
using LUO.Game.Movement;

namespace Luo.Gameplay.Tests;

internal static class PaintSuite
{
    private sealed class EmptyStore : ISaveStore
    {
        public T? Read<T>(string key) => default;
        public void Write<T>(string key, T value) { }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    internal static void Run(Action<string, Action> run)
    {
        run("paint projection orientation, size and color", () =>
        {
            var point = new Vector3(2, 3, 4);
            foreach (var normal in new[] { Vector3.UnitZ, Vector3.UnitY, Vector3.UnitX })
            {
                var decal = PaintTool.Project(point, normal, Quaternion.Identity, "blue", PaintSize.Medium);
                Check(Matrix4x4.Invert(decal.WorldToLocal, out var localToWorld), "invertible");
                var center = Vector3.Transform(Vector3.Zero, localToWorld);
                Check(Vector3.Distance(center, point + normal * .002f) < .0001f, "center");
                var forward = Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitZ, localToWorld));
                Check(Vector3.Distance(forward, -normal) < .0001f, "projection normal");
                float width = Vector3.TransformNormal(Vector3.UnitX, localToWorld).Length();
                Check(MathF.Abs(width * SourcePlayer.HuPerUnit - 4) < .001f, "HU width");
                Check(decal.Color == new Vector4(0, 0, 1, 1) && decal.Texture == PaintTool.Texture, "color and texture");
            }
            Check(PaintTool.DiameterHu(PaintSize.Small) < 4 && PaintTool.DiameterHu(PaintSize.Big) > 4, "size order");
            var custom = PaintTool.Project(point, Vector3.UnitZ, Quaternion.Identity, "red", 3.25f);
            Check(Matrix4x4.Invert(custom.WorldToLocal, out var transform), "custom transform");
            float customWidth = Vector3.TransformNormal(Vector3.UnitX, transform).Length() * SourcePlayer.HuPerUnit;
            Check(MathF.Abs(customWidth - 3.25f) < .001f, "custom HU width");
            Check(PaintTool.DiameterHu(PaintSize.Big, float.NaN) == PaintTool.DiameterHu(PaintSize.Big), "invalid override");
        });
    }

    internal static void Layers(string name, Func<IPhysicsWorld> create, Action<string, Action> run)
    {
        run(name + " paint raycast layers", () =>
        {
            using var world = create();
            uint Add(uint id, uint layer, float z, bool sensor = false) => world.AddBody(
                new ColliderSpec { Kind = ShapeKind.Box, Layer = layer, Sensor = sensor, HalfExtents = new(2, 2, .1f) },
                new(0, 0, z), Quaternion.Identity, Vector3.One, id);
            Add(1, 0, .5f, true);
            Add(2, 2, 1);
            uint surface = Add(3, 0, 2);
            var context = new GameContext { Physics = world, Level = new(), Bodies = new Dictionary<uint, uint>(),
                Saves = new EmptyStore(), RequestLevel = _ => { }, RequestExit = () => { }, Log = _ => { } };
            var paint = new PaintTool();
            Check(paint.Place(context, "red", PaintSize.Medium), "visible surface not painted");
            Check(Matrix4x4.Invert(paint.Marks.Single().WorldToLocal, out var transform), "paint transform");
            var center = Vector3.Transform(Vector3.Zero, transform);
            Check(center.Z > 1.8f && center.Z < 1.95f, $"ignored layer blocked surface: {center}");
            paint.Clear(); world.Remove(surface);
            Check(!paint.Place(context, "red", PaintSize.Medium), "ignored layer or trigger was painted");
        });
    }

    internal static void World(string name, Func<IPhysicsWorld> create, Action<string, Action> run)
    {
        run(name + " paint sampling, limit, views and clear", () =>
        {
            using var world = create();
            world.AddBody(new ColliderSpec { Kind = ShapeKind.Box, HalfExtents = new(20, 20, .1f) },
                new(0, 0, 2), Quaternion.Identity, Vector3.One, 1);
            var context = new GameContext { Physics = world, Level = new(), Bodies = new Dictionary<uint, uint>(),
                Saves = new EmptyStore(), RequestLevel = _ => { }, RequestExit = () => { }, Log = _ => { } };
            var view = new SceneRenderView();
            context.Rendering.Views.Add(view);
            var authored = new SceneDecal(Matrix4x4.Identity, Vector4.One);
            context.Rendering.Main.Decals.Add(authored);
            var paint = new PaintTool();
            Check(paint.Tick(context, 1f / 128, true, true, "red", 3.25f), "first custom mark");
            Check(Matrix4x4.Invert(paint.Marks.Single().WorldToLocal, out var markTransform) &&
                MathF.Abs(Vector3.TransformNormal(Vector3.UnitX, markTransform).Length() * SourcePlayer.HuPerUnit - 3.25f) < .001f,
                "custom mark width");
            Check(!paint.Place(context, "red", PaintSize.Medium), "minimum spacing");
            context.Camera.Position = new(.04f, 0, 0);
            for (int i = 0; i < 8; i++) paint.Tick(context, 1f / 128, false, true, "red", PaintSize.Medium);
            Check(paint.Count == 1, "sample interval");
            for (int i = 0; i < 8; i++) paint.Tick(context, 1f / 128, false, true, "red", PaintSize.Medium);
            Check(paint.Count == 2, "held sample");
            paint.Tick(context, 1f / 128, false, false, "red", PaintSize.Medium);
            for (int i = 1; i <= PaintTool.MaximumMarks; i++)
            {
                context.Camera.Position = new(i * .03f + .1f, 0, 0);
                Check(paint.Place(context, "green", PaintSize.Small), "mark " + i);
            }
            Check(paint.Count == PaintTool.MaximumMarks && view.Features.Decals.Count == PaintTool.MaximumMarks &&
                context.Rendering.Main.Decals.Count == PaintTool.MaximumMarks + 1, "capacity and views");
            paint.Clear();
            Check(paint.Count == 0 && view.Features.Decals.Count == 0 &&
                context.Rendering.Main.Decals.SequenceEqual(new[] { authored }), "clear preserves authored decals");
        });
    }
}
