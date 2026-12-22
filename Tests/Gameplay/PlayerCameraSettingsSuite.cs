using System.Numerics;
using Luo.Engine;
using Luo.Physics;
using LUO.Game.Gameplay;
using LUO.Game.Movement;

namespace Luo.Gameplay.Tests;

internal static class PlayerCameraSettingsSuite
{
    public static void Run(Action<string, Action> run, string name, Func<IPhysicsWorld> create)
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
        }
        static bool SameView(Quaternion a, Quaternion b) => MathF.Abs(Quaternion.Dot(a, b)) > .999999f;
        var baseline = PlayerCameraSettings.Default;
        run(name + " imported camera settings", () =>
        {
            Check(MathF.Abs(baseline.VerticalFov - 73.73979f) < .00001f &&
                baseline.Near == .01f && baseline.PortalNear == .01905f && baseline.Far == 1000 &&
                baseline.HorizontalSensitivity == 1 && baseline.VerticalSensitivity == 1 &&
                baseline.MinYRotation == -90 && baseline.MaxYRotation == 90 && !baseline.LockView &&
                baseline.InitialViewEulerDegrees == new CameraEuler(0, 90, 0) &&
                Vector3.Distance(Vector3.Transform(Vector3.UnitZ, baseline.InitialViewRotation), Vector3.UnitX) < .0001f,
                "nested camera settings");
        });
        run(name + " camera axis sensitivity and lock", () =>
        {
            using var world = create();
            var settings = baseline with { HorizontalSensitivity = 2, VerticalSensitivity = .5f };
            var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, cameraSettings: settings);
            player.Step(new InputState { Look = new(.2f, .4f) }, SourcePlayer.TickInterval);
            Check(SameView(player.ViewRotation, Quaternion.CreateFromYawPitchRoll(.4f, .2f, 0)),
                "independent axis sensitivity");
            var locked = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity,
                cameraSettings: settings with { LockView = true });
            locked.Step(new InputState { Look = new(.2f, .4f) }, SourcePlayer.TickInterval);
            Check(SameView(locked.ViewRotation, Quaternion.Identity), "locked view moved");
        });
        run(name + " camera asymmetric pitch and gravity", () =>
        {
            using var world = create();
            var settings = baseline with { MinYRotation = -30, MaxYRotation = 60 };
            var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity, cameraSettings: settings);
            player.Step(new InputState { Look = new(0, -10) }, SourcePlayer.TickInterval);
            Check(SameView(player.ViewRotation, Quaternion.CreateFromYawPitchRoll(0, -MathF.PI / 6, 0)),
                "upper view limit");
            player.Step(new InputState { Look = new(0, 10) }, SourcePlayer.TickInterval);
            Check(SameView(player.ViewRotation, Quaternion.CreateFromYawPitchRoll(0, MathF.PI / 3, 0)),
                "lower view limit");
            player.SetGravity(-1);
            player.Step(new InputState { Look = new(0, -10) }, SourcePlayer.TickInterval);
            var expected = Quaternion.CreateFromYawPitchRoll(0, MathF.PI / 3, -MathF.PI);
            Check(SameView(player.ViewRotation, expected), "inverted world pitch limit");
        });
        run(name + " applied view yaw for jump statistics", () =>
        {
            using var world = create();
            const float rad = MathF.PI / 180f;
            var settings = baseline with { HorizontalSensitivity = .5f };
            var player = new SourcePlayer(world, Vector3.Zero,
                Quaternion.CreateFromYawPitchRoll(179 * rad, 0, 0), cameraSettings: settings);
            player.Step(new InputState { Look = new(4 * rad, 0) }, SourcePlayer.TickInterval, 2);
            Check(MathF.Abs(player.ViewYawDeltaDegrees - 4) < .001f, "positive wrap and scaling");
            player.Step(new InputState { Look = new(-4 * rad, 0) }, SourcePlayer.TickInterval, 2);
            Check(MathF.Abs(player.ViewYawDeltaDegrees + 4) < .001f, "negative wrap");
            player.SetGravity(-1);
            player.Step(new InputState { Look = new(4 * rad, 0) }, SourcePlayer.TickInterval, 2);
            Check(MathF.Abs(player.ViewYawDeltaDegrees + 4) < .001f, "inverted world yaw");
            var locked = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity,
                cameraSettings: settings with { LockView = true });
            locked.Step(new InputState { Look = new(1, 0) }, SourcePlayer.TickInterval);
            Check(locked.ViewYawDeltaDegrees == 0, "locked view must not create a strafe");
            locked.SetViewRotation(Quaternion.Identity);
            Check(locked.ViewYawDeltaDegrees == 0, "view reset clears delta");
        });
        run(name + " camera settings validation", () =>
        {
            static bool Invalid(PlayerCameraSettings value)
            {
                try { value.Validate(); return false; }
                catch (InvalidDataException) { return true; }
            }
            Check(Invalid(baseline with { Near = float.NaN }) &&
                Invalid(baseline with { Far = .001f }) &&
                Invalid(baseline with { MinYRotation = 10, MaxYRotation = -10 }) &&
                Invalid(baseline with { HorizontalSensitivity = float.PositiveInfinity }) &&
                Invalid(baseline with { InitialViewEulerDegrees = new(0, 90, 1) }),
                "invalid camera configuration");
        });
    }
}
