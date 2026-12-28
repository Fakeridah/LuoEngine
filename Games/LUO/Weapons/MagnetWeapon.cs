using System.Numerics;
using Luo.Engine;
using LUO.Game.Movement;

namespace LUO.Game.Weapons;

/// <summary>Unity <c>MagnetGun</c> — trigger volume collects <c>Magnet</c> bodies; Gilbert force in FixedUpdate.</summary>
public sealed class MagnetWeapon : WeaponController
{
    private const float DefaultGunForce = 20f;
    private const float DefaultGunPermeability = 0.05f;
    private const float MaxForce = 1000f;
    private const int UnityMagnetGunLayer = 0;
    // Player.prefab → Magnetor/MagnetGun transform + Cone.obj. The active
    // MeshCollider is a 20-sided cone, not a range cube. Its axis runs from
    // camera-local z=.2299846 to z=5.2299846, centred at (.1,-2.0534927).
    private const float TriggerCenterX = 0.1f;
    private const float TriggerCenterY = -2.0534927f;
    private const float TriggerApexZ = 0.2299846f;
    private const float TriggerLength = 5f;
    private const float TriggerRadius = 1f;
    // Player.prefab overrides Magnetor.MagnetGun.magnetPos to the Magnet child
    // and changes its local Y to 2.5; transform through the authored gun pose.
    private static readonly Vector3 MagnetPositionLocal = new(0.1f, -0.0520001f, 1.7262816f);
    private static readonly Vector2[] TriggerRing = BuildTriggerRing();
    private readonly HashSet<uint> trackedBodies = [];
    private readonly Dictionary<uint, MagnetSample> magnets = [];
    private readonly record struct MagnetSample(uint Body, float Force, float Permeability, float Mass);

    public ParticleSystem? Particles { get; set; }
    private bool? particleEmission;

    public override void FixedUpdateWeapon(GameContext context, SourcePlayer player, InputState input, float dt)
    {
        TickCooldown(dt);
        if (player.SolidWorld is null) { SetParticleEmission(false, null); return; }
        UpdateTrackedMagnets(context, player);
        bool repulse = Primary && !input.SecondaryFireHeld;
        bool attract = input.SecondaryFireHeld && !input.PrimaryFireHeld;
        if (repulse)
        {
            SetParticleEmission(true, Muzzle(player));
            ApplyForces(context, player, attract: false, dt);
        }
        else if (attract)
        {
            SetParticleEmission(true, Muzzle(player));
            ApplyForces(context, player, attract: true, dt);
        }
        else SetParticleEmission(false, null);
    }

    internal void SetParticleEmission(bool active, Vector3? muzzle)
    {
        if (Particles is null) return;
        if (active && muzzle is { } position)
            Particles.Pose = Matrix4x4.CreateTranslation(position);
        if (particleEmission == active) return;
        Particles.SetParameter("EmissionRate", active ? 20f : 0f);
        particleEmission = active;
    }

    private void UpdateTrackedMagnets(GameContext context, SourcePlayer player)
    {
        var seen = new HashSet<uint>();
        Quaternion viewRotation = player.ViewRotation;
        Vector3 eye = player.EyePosition;
        Vector3 center = eye + Vector3.Transform(
            new Vector3(TriggerCenterX, TriggerCenterY, TriggerApexZ + TriggerLength * 0.5f), viewRotation);
        foreach (var hit in context.Physics.OverlapBox(center, new(TriggerRadius, TriggerRadius, TriggerLength * 0.5f), viewRotation,
                     context.LayerTags.CollisionMasks[UnityMagnetGunLayer]))
        {
            if (hit.Body == 0) continue;
            var obj = WeaponGameplayTags.FindObject(context.Level.Objects, hit.Entity);
            if (!WeaponGameplayTags.IsMagnet(obj) || obj?.Collider?.Motion is not MotionKind.Dynamic) continue;
            BodyPose pose = context.Physics.GetPose(hit.Body);
            var collider = obj.Collider;
            Vector3 objectCenter = pose.Position + Vector3.Transform(collider.Center * obj.Scale, pose.Rotation);
            float bodyRadius = ColliderBoundingRadius(collider, obj.Scale, pose.Rotation);
            if (!InsideTriggerCone(objectCenter, bodyRadius, eye, viewRotation)) continue;
            seen.Add(hit.Body);
            float force = WeaponGameplayTags.MagnetForce(obj) * DefaultGunForce;
            float mass = MathF.Max(obj?.Collider?.Mass ?? 1f, 1e-4f);
            magnets[hit.Body] = new(hit.Body, force, DefaultGunPermeability, mass);
        }
        trackedBodies.RemoveWhere(b => !seen.Contains(b));
        foreach (uint body in seen) trackedBodies.Add(body);
        foreach (uint body in magnets.Keys.Where(b => !seen.Contains(b)).ToList()) magnets.Remove(body);
    }

    private static Vector3 Muzzle(SourcePlayer player) =>
        player.EyePosition + Vector3.Transform(MagnetPositionLocal, player.ViewRotation);

    private static Vector2[] BuildTriggerRing()
    {
        var ring = new Vector2[20];
        for (int i = 0; i < ring.Length; i++)
        {
            float angle = -MathF.PI * 0.5f - i * (MathF.Tau / ring.Length);
            ring[i] = new(MathF.Cos(angle), MathF.Sin(angle));
        }
        return ring;
    }

    private static bool InsideTriggerCone(Vector3 worldCenter, float bodyRadius,
        Vector3 eye, Quaternion viewRotation)
    {
        Vector3 local = Vector3.Transform(worldCenter - eye, Quaternion.Inverse(viewRotation));
        float axial = local.Z - TriggerApexZ;
        if (axial < -bodyRadius || axial > TriggerLength + bodyRadius) return false;
        float radius = Math.Clamp(axial / TriggerLength, 0f, 1f) * TriggerRadius;
        Vector2 radial = new(local.X - TriggerCenterX, local.Y - TriggerCenterY);
        if (radius <= 1e-6f) return radial.Length() <= bodyRadius;

        // Match Cone.obj's regular 20-edge cross section, expanded by the
        // target collider's bounding radius like an overlap trigger query.
        for (int i = 0; i < TriggerRing.Length; i++)
        {
            Vector2 a = TriggerRing[i] * radius;
            Vector2 b = TriggerRing[(i + 1) % TriggerRing.Length] * radius;
            Vector2 edge = b - a;
            float signedDistance = (edge.X * (radial.Y - a.Y) - edge.Y * (radial.X - a.X)) /
                MathF.Max(edge.Length(), 1e-6f);
            if (signedDistance > bodyRadius) return false;
        }
        return true;
    }

    private static float ColliderBoundingRadius(ColliderSpec collider, Vector3 scale, Quaternion rotation)
    {
        Vector3 absScale = Vector3.Abs(scale);
        Vector3 localHalf = collider.Kind switch
        {
            ShapeKind.Sphere => new(collider.Radius * absScale.X, collider.Radius * absScale.Y,
                collider.Radius * absScale.Z),
            ShapeKind.Capsule => new(collider.Radius * absScale.X, collider.Height * 0.5f * absScale.Y,
                collider.Radius * absScale.Z),
            _ => collider.HalfExtents * absScale,
        };
        Vector3 x = Vector3.Transform(new Vector3(localHalf.X, 0, 0), rotation);
        Vector3 y = Vector3.Transform(new Vector3(0, localHalf.Y, 0), rotation);
        Vector3 z = Vector3.Transform(new Vector3(0, 0, localHalf.Z), rotation);
        return (Vector3.Abs(x) + Vector3.Abs(y) + Vector3.Abs(z)).Length();
    }

    private void ApplyForces(GameContext context, SourcePlayer player, bool attract, float dt)
    {
        Vector3 muzzle = Muzzle(player);
        Vector3 playerKick = Vector3.Zero;
        foreach (uint body in trackedBodies)
        {
            if (!magnets.TryGetValue(body, out var sample)) continue;
            var pose = context.Physics.GetPose(body);
            var f = Gilbert(muzzle, pose.Position, sample.Permeability, sample.Force) * sample.Force;
            if (f.LengthSquared() < 1e-12f) continue;
            var rawTargetForce = f * (attract ? 1f : -1f);
            var targetForce = rawTargetForce;
            if (targetForce.Length() > MaxForce) targetForce = Vector3.Normalize(targetForce) * MaxForce;
            var velocity = context.Physics.GetVelocity(body);
            context.Physics.SetVelocity(body, velocity + targetForce * (dt / sample.Mass));
            playerKick -= rawTargetForce * dt;
        }
        if (playerKick.LengthSquared() > 0 && playerKick.Length() < 2000f * dt)
            player.SetVelocity(player.Velocity + playerKick / 20f);
    }

    private static Vector3 Gilbert(Vector3 muzzle, Vector3 magnet, float permeability, float magnetForce)
    {
        var r = muzzle - magnet;
        float dist = r.Length();
        if (dist < 1e-3f) return Vector3.Zero;
        float scalar = permeability * magnetForce / (4f * MathF.PI * dist);
        return scalar * Vector3.Normalize(r);
    }
}
