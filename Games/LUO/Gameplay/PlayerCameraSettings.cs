using System.Numerics;
using System.Text.Json;
using Luo.Engine;

namespace LUO.Game.Gameplay;

public readonly record struct CameraEuler(float X, float Y, float Z);

// Values exported from the PlayerAiming component and its camera.
public sealed record PlayerCameraSettings
{
    public required float VerticalFov { get; init; }
    public required float Near { get; init; }
    public required float PortalNear { get; init; }
    public required float Far { get; init; }
    public required float HorizontalSensitivity { get; init; }
    public required float VerticalSensitivity { get; init; }
    public required float MinYRotation { get; init; }
    public required float MaxYRotation { get; init; }
    public required bool LockView { get; init; }
    public required CameraEuler InitialViewEulerDegrees { get; init; }

    public Quaternion InitialViewRotation
    {
        get
        {
            const float radians = MathF.PI / 180f;
            var e = InitialViewEulerDegrees;
            return Quaternion.CreateFromYawPitchRoll(e.Y * radians, e.X * radians, e.Z * radians);
        }
    }

    public static PlayerCameraSettings Default { get; } = Load();

    private static PlayerCameraSettings Load()
    {
        using var stream = typeof(PlayerCameraSettings).Assembly.GetManifestResourceStream("LUO.Game.first-level-camera.json")
            ?? throw new InvalidDataException("Missing player camera settings.");
        return (JsonSerializer.Deserialize<PlayerCameraSettings>(stream, LuoJson.Options)
            ?? throw new InvalidDataException("Empty player camera settings.")).Validate();
    }

    public PlayerCameraSettings Validate()
    {
        if (!float.IsFinite(VerticalFov) || VerticalFov <= 0 || VerticalFov >= 180 ||
            !float.IsFinite(Near) || !float.IsFinite(PortalNear) || !float.IsFinite(Far) ||
            Near <= 0 || PortalNear <= 0 || Far <= Near || Far <= PortalNear ||
            !float.IsFinite(HorizontalSensitivity) || !float.IsFinite(VerticalSensitivity) ||
            !float.IsFinite(MinYRotation) || !float.IsFinite(MaxYRotation) || MinYRotation > MaxYRotation ||
            !float.IsFinite(InitialViewEulerDegrees.X) || !float.IsFinite(InitialViewEulerDegrees.Y) ||
            InitialViewEulerDegrees.Z != 0)
            throw new InvalidDataException("Invalid player camera settings.");
        return this;
    }

    // Unity clamps its world-space X Euler angle. The movement player stores
    // pitch in the gravity-relative frame, with positive values looking up.
    public float ClampPitch(float pitch, int gravitySign)
    {
        float worldPitch = pitch * gravitySign;
        worldPitch = Math.Clamp(worldPitch, -MaxYRotation * (MathF.PI / 180f),
            -MinYRotation * (MathF.PI / 180f));
        return worldPitch * gravitySign;
    }
}
