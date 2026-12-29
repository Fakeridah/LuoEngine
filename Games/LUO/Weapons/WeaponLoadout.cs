using System.Numerics;
using Luo.Engine;
using LUO.Game.Gameplay;
using LUO.Game.Movement;
using LUO.Game.Weapons.Ring;

namespace LUO.Game.Weapons;

public enum WeaponKind { PortalGun, MagnetGun, LaserGun, ParticleWeapon, ParticleBullet }

public sealed class WeaponLoadout
{
    private readonly WeaponController[] weapons;
    private readonly Action<string>? notify;
    private int active;
    private int lastActive = -1;

    public RingMenu Ring { get; }
    public PlayerPortalPlacement PortalPlacement { get; }
    public ParticleSystemManager Particles { get; }
    public WeaponKind ActiveKind => (WeaponKind)active;

    private WeaponLoadout(WeaponController[] weapons, PlayerPortalPlacement placement, Action<string>? notify,
        ParticleSystemManager particles)
    {
        this.weapons = weapons;
        this.notify = notify;
        PortalPlacement = placement;
        Particles = particles;
        Ring = WeaponRingCatalog.CreateRoot(Select);
    }

    public bool RingMenuOpen => Ring.IsOpen;

    public static WeaponLoadout? CreateForLevel(string levelId, SceneRenderPlan rendering, Action refreshPortals,
        Func<IReadOnlyList<PortalPassage>> getPassages, Action<string>? notify = null, Action<string>? log = null)
    {
        if (levelId is not (LuoGameModule.FirstLevel or LuoGameModule.PortalLabLevel))
            return null;
        var placement = new PlayerPortalPlacement();
        var particles = new ParticleSystemManager(rendering);
        RegisterParticleAssets(particles);
        var laserParticles = particles.PlayEffect("Laser", Matrix4x4.Identity);
        var magnetParticles = particles.PlayEffect("MagnetWave", Matrix4x4.Identity);
        var primaryParticles = particles.PlayEffect("WhiteGlow", Matrix4x4.Identity);
        var secondaryParticles = particles.PlayEffect("BlackGlow", Matrix4x4.Identity);
        var bulletParticles = particles.PlayEffect("Sparks", Matrix4x4.Identity);
        var list = new WeaponController[]
        {
            new PortalPlacementWeapon(placement, refreshPortals, log),
            new MagnetWeapon { Particles = magnetParticles },
            new LaserWeapon
            {
                GetPassages = getPassages,
                GetUnpairedPortals = placement.GetUnpairedSides,
                Particles = laserParticles,
            },
            new ParticleWeapon(primaryParticles, secondaryParticles),
            new ParticleBulletWeapon(bulletParticles),
        };
        return new WeaponLoadout(list, placement, notify, particles);
    }

    private static void RegisterParticleAssets(ParticleSystemManager particles)
    {
        var assembly=typeof(WeaponLoadout).Assembly;
        string[] resources=assembly.GetManifestResourceNames();
        Array.Sort(resources,StringComparer.Ordinal);
        const string resourcePrefix="LUO.Game.Content.Vfx.";
        const string resourceSuffix=".json";
        int registeredAssets=0;
        foreach(string resource in resources)
        {
            if(!resource.StartsWith(resourcePrefix,StringComparison.Ordinal) ||
               !resource.EndsWith(resourceSuffix,StringComparison.Ordinal)) continue;
            using var stream=assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidDataException("Missing particle effect asset: "+resource);
            particles.RegisterAsset(ParticleEffectAsset.Load(stream));
            registeredAssets++;
        }

        // Content is copied as a directory into preview packages. Scanning it lets new
        // effects ship as JSON without adding another EmbeddedResource project entry.
        string outputContent=Path.Combine(AppContext.BaseDirectory,"Content","Vfx");
        string currentContent=Path.Combine(Environment.CurrentDirectory,"Content","Vfx");
        registeredAssets+=particles.RegisterAssetsFromDirectory(outputContent);
        if(!StringComparer.OrdinalIgnoreCase.Equals(currentContent,outputContent))
            registeredAssets+=particles.RegisterAssetsFromDirectory(currentContent);
        string? repositoryContent=FindRepositoryVfxDirectory(Environment.CurrentDirectory)
            ?? FindRepositoryVfxDirectory(AppContext.BaseDirectory);
        if(repositoryContent is not null &&
           !StringComparer.OrdinalIgnoreCase.Equals(repositoryContent,outputContent) &&
           !StringComparer.OrdinalIgnoreCase.Equals(repositoryContent,currentContent))
            registeredAssets+=particles.RegisterAssetsFromDirectory(repositoryContent);

        if(registeredAssets==0)
            throw new InvalidDataException("No particle effect assets were found in embedded resources or Content/Vfx.");
    }

    private static string? FindRepositoryVfxDirectory(string startDirectory)
    {
        for(DirectoryInfo? directory=new(startDirectory);directory is not null;directory=directory.Parent)
            if(File.Exists(Path.Combine(directory.FullName,"Games","LUO","LUO.Game.csproj")))
                return Path.Combine(directory.FullName,"Games","LUO","Content","Vfx");
        return null;
    }

    public void Dispose() => Particles.Dispose();

    public void Prepare() => SyncLockShoot();

    public void CycleNext()
    {
        if (weapons.Length == 0) return;
        Select((active + 1) % weapons.Length);
    }

    public void Select(int index)
    {
        if (index < 0 || index >= weapons.Length) return;
        active = index;
        // Input-driven emitters only receive new data from their active weapon.
        if (weapons.Length > 1 && weapons[1] is MagnetWeapon magnet) magnet.SetParticleEmission(false, null);
        if (weapons.Length > 2 && weapons[2] is LaserWeapon laser) laser.ClearParticleInputs();
        if (weapons.Length > 3 && weapons[3] is ParticleWeapon particleWeapon) particleWeapon.Clear();
        if (weapons.Length > 4 && weapons[4] is ParticleBulletWeapon particleBullet) particleBullet.Clear();
        notify?.Invoke(ActiveKind switch
        {
            WeaponKind.PortalGun => "Weapon: PortalGun",
            WeaponKind.MagnetGun => "Weapon: MagnetGun",
            WeaponKind.LaserGun => "Weapon: LaserGun",
            WeaponKind.ParticleWeapon => "Weapon: ParticleWeapon",
            WeaponKind.ParticleBullet => "Weapon: ParticleBullet",
            _ => ActiveKind.ToString()
        });
    }

    // Unity ViewModelRendererFeature.cs:36,58-80: dedicated main-camera pass with near=0.001,
    // drawn after portal pass with cleared depth; portal RTs exclude the viewmodel layer.
    private const float ViewModelNearClip = 0.001f;
    private const uint ViewModelIdBase = 0xFFFF_0000u;

    /// <summary>Per-frame Update (mirrors Unity Portal.Update VFX lerp + placement gate).</summary>
    public void Update(GameContext context, SourcePlayer player, float dt,
        Action? syncPortalFramesBeforeWeaponUpdate = null)
    {
        PortalPlacement.UpdateAttachmentPoses(context.Level.Objects);
        PortalPlacement.UpdatePlacementGates(player);
        PortalPlacement.TickVfx(dt);
        SyncLockShoot();
        syncPortalFramesBeforeWeaponUpdate?.Invoke();
        if (!Ring.IsOpen && !WeaponInput.IsConsoleBlocked(context))
            weapons[active].UpdateWeapon(context, player, context.RenderFrameWeaponInput, dt);
    }

    // Unity ApplyMainCameraPortalPose then ViewModelRendererFeature: gun mesh follows the mapped eye.
    public void PresentViewModel(GameContext context)
    {
        // Unity ViewModelPass rebuilds its render list every frame; portal RTs never receive these overlays.
        context.Rendering.Main.Overlays.Clear();
        if (Ring.IsOpen) return;
        var camera = context.Camera;
        var view = new CameraState
        {
            Position = camera.Position,
            Rotation = camera.Rotation,
            VerticalFov = camera.VerticalFov,
            Near = ViewModelNearClip,
            Far = camera.Far
        };
        Vector4 bodyColor = ActiveKind switch
        {
            WeaponKind.MagnetGun => new(.18f, .55f, .95f, 1f),
            WeaponKind.LaserGun => new(.9f, .2f, .18f, 1f),
            _ => new(.34f, .38f, .44f, 1f)
        };
        Vector3 offset = ActiveKind switch
        {
            WeaponKind.MagnetGun => new(.29f, -.23f, .58f),
            WeaponKind.LaserGun => new(.31f, -.22f, .62f),
            _ => new(.30f, -.24f, .55f)
        };

        void Add(uint id, Vector3 local, Quaternion localRot, Vector3 scale, Vector4 colour, string mesh)
        {
            var worldRot = Quaternion.Normalize(camera.Rotation * localRot);
            var world = camera.Position + Vector3.Transform(local, camera.Rotation);
            context.Rendering.Main.Overlays.Add(new SceneOverlay(
                new SceneObject
                {
                    Id = id,
                    Name = "ViewModel " + ActiveKind,
                    Position = world,
                    Rotation = worldRot,
                    Scale = scale,
                    Mesh = mesh,
                    Visible = true,
                    Material = new LitMaterial { BaseColor = colour, Smoothness = .35f }
                },
                view,
                Unlit: true));
        }

        if (ActiveKind == WeaponKind.PortalGun)
        {
            // Player.prefab viewmodel root: pos (0.02369,-0.00549,0.02916), rot 80°X, scale 0.005.
            var holderPos = new Vector3(0.02369f, -0.00549f, 0.02916f);
            var holderRot = new Quaternion(0.6427876f, 0f, 0f, 0.7660445f);
            const float holderScale = 0.005f;
            void AddTaichi(uint id, Quaternion childRot, Vector4 colour)
            {
                var local = holderPos + Vector3.Transform(Vector3.Zero, holderRot);
                Add(id, local, Quaternion.Normalize(holderRot * childRot), new Vector3(holderScale), colour,
                    "Content/Meshes/taichi.obj");
                var sphereLocal = holderPos + Vector3.Transform(Vector3.Transform(new Vector3(0f, 0.5f, 0f), childRot) * holderScale, holderRot);
                Add(id + 10, sphereLocal, Quaternion.Normalize(holderRot * childRot), new Vector3(0.4f * holderScale), colour, "sphere");
            }
            AddTaichi(ViewModelIdBase, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI), Vector4.One);
            AddTaichi(ViewModelIdBase + 1, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI * .5f), Vector4.Zero with { W = 1f });

        }
        else
        {
            Add(ViewModelIdBase, offset, Quaternion.Identity, new Vector3(.09f, .10f, .42f), bodyColor, "cube");
            Add(ViewModelIdBase + 1, offset + new Vector3(0f, .015f, .31f), Quaternion.Identity, new Vector3(.05f, .05f, .24f),
                new Vector4(bodyColor.X * .7f, bodyColor.Y * .7f, bodyColor.Z * .7f, 1f), "cube");
            Add(ViewModelIdBase + 2, offset + new Vector3(0f, .045f, .12f), Quaternion.Identity, new Vector3(.03f, .025f, .08f),
                new Vector4(MathF.Min(1f, bodyColor.X * 1.4f), MathF.Min(1f, bodyColor.Y * 1.4f), MathF.Min(1f, bodyColor.Z * 1.4f), 1f), "cube");
        }
    }

    public void FixedUpdate(GameContext context, SourcePlayer player, InputState input, float dt)
    {
        context.WeaponRingMenuOpen = Ring.IsOpen;
        bool inputBlocked = WeaponInput.IsConsoleBlocked(context);
        if (PressedKey(input, "D1", "Digit1")) { Select(0); Ring.Close(); }
        if (PressedKey(input, "D2", "Digit2")) { Select(1); Ring.Close(); }
        if (PressedKey(input, "D3", "Digit3")) { Select(2); Ring.Close(); }
        if (PressedKey(input, "D4", "Digit4")) { Select(3); Ring.Close(); }
        if (PressedKey(input, "D5", "Digit5")) { Select(4); Ring.Close(); }
        // Unity SurfCharacter.IsWheelUp: wheel is gokz jump (SourcePlayer/PlayerHud), never weapon switching.

        if (Ring.IsOpen)
        {
            if (weapons.Length > 1 && weapons[1] is MagnetWeapon magnet) magnet.SetParticleEmission(false, null);
            if (weapons.Length > 2 && weapons[2] is LaserWeapon laser) laser.ClearParticleInputs();
            if (weapons.Length > 3 && weapons[3] is ParticleWeapon particleWeapon) particleWeapon.Clear();
            if (weapons.Length > 4 && weapons[4] is ParticleBulletWeapon particleBullet) particleBullet.Clear();
            if (PressedKey(input, "Tab") || PressedKey(input, "Escape"))
                Ring.Close();
            else if ((input.PrimaryFirePressed || input.Pressed.Contains("MouseLeft")) &&
                context.Presentation is { Width: > 0, Height: > 0 } host)
                Ring.TryActivatePrimary(width: host.Width, height: host.Height);
            foreach (var weapon in weapons)
                weapon.SampleInput(input, consoleInputBlocked: true);
            Particles.FixedUpdate(dt, context.Camera.Rotation);
            SyncLockShoot();
            context.WeaponRingMenuOpen = Ring.IsOpen;
            return;
        }

        if (PressedKey(input, "Tab"))
        {
            Ring.Open();
            context.WeaponRingMenuOpen = true;
            SyncLockShoot();
            return;
        }

        foreach (var weapon in weapons)
            weapon.SampleInput(input, inputBlocked);
        if (weapons.Length == 0) return;
        if (active != lastActive)
        {
            lastActive = active;
            context.Log($"[Weapon] {ActiveKind}");
        }
        SyncLockShoot();
        weapons[active].TickCooldown(dt);
        weapons[active].FixedUpdateWeapon(context, player, input, dt);
        Particles.FixedUpdate(dt, context.Camera.Rotation);
        context.WeaponRingMenuOpen = Ring.IsOpen;
    }

    public void PresentRing(GameContext context)
    {
        if (context.Presentation is { } host)
        {
            host.PointerCapture = Ring.IsOpen;
            if (Ring.IsOpen)
            {
                host.PointerClick = p =>
                {
                    Ring.TryActivatePrimary(p, host.Width, host.Height);
                    context.WeaponRingMenuOpen = Ring.IsOpen;
                    host.PointerCapture = Ring.IsOpen;
                };
            }
        }
        Ring.Present(context);
        Ring.Draw(context);
    }

    private void SyncLockShoot()
    {
        bool block = Ring.IsOpen;
        for (int i = 0; i < weapons.Length; i++)
            weapons[i].LockShoot = !block && i == active;
    }

    private static bool PressedKey(InputState input, params string[] names)
    {
        foreach (var name in names)
            if (input.Pressed.Contains(name)) return true;
        return false;
    }
}
