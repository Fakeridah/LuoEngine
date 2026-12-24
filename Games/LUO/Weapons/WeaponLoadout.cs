using System.Numerics;
using Luo.Engine;
using LUO.Game.Gameplay;
using LUO.Game.Movement;
using LUO.Game.Weapons.Ring;

namespace LUO.Game.Weapons;

public enum WeaponKind { PortalGun, MagnetGun, LaserGun }

public sealed class WeaponLoadout
{
    private readonly WeaponController[] weapons;
    private readonly Action<string>? notify;
    private int active;
    private int lastActive = -1;

    public RingMenu Ring { get; }
    public PlayerPortalPlacement PortalPlacement { get; }
    public WeaponKind ActiveKind => (WeaponKind)active;

    private WeaponLoadout(WeaponController[] weapons, PlayerPortalPlacement placement, Action<string>? notify)
    {
        this.weapons = weapons;
        this.notify = notify;
        PortalPlacement = placement;
        Ring = WeaponRingCatalog.CreateRoot(Select);
    }

    public bool RingMenuOpen => Ring.IsOpen;

    public static WeaponLoadout? CreateForLevel(string levelId, Action refreshPortals,
        Func<IReadOnlyList<PortalPassage>> getPassages, Action<string>? notify = null)
    {
        if (levelId is not (LuoGameModule.FirstLevel or LuoGameModule.PortalLabLevel))
            return null;
        var placement = new PlayerPortalPlacement();
        var list = new WeaponController[]
        {
            new PortalPlacementWeapon(placement, refreshPortals, notify),
            new MagnetWeapon(),
            new LaserWeapon { GetPassages = getPassages },
        };
        return new WeaponLoadout(list, placement, notify);
    }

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
        notify?.Invoke(ActiveKind switch
        {
            WeaponKind.PortalGun => "Weapon: PortalGun",
            WeaponKind.MagnetGun => "Weapon: MagnetGun",
            WeaponKind.LaserGun => "Weapon: LaserGun",
            _ => ActiveKind.ToString()
        });
    }

    // Unity ViewModelRendererFeature.cs:36,58-80: dedicated main-camera pass with near=0.001,
    // drawn after portal pass with cleared depth; portal RTs exclude the viewmodel layer.
    private const float ViewModelNearClip = 0.001f;
    private const uint ViewModelIdBase = 0xFFFF_0000u;

    /// <summary>Per-frame Update (mirrors Unity Portal.Update VFX lerp + placement gate).</summary>
    public void Update(GameContext context, SourcePlayer player, float dt)
    {
        PortalPlacement.UpdateAttachmentPoses(context.Level.Objects);
        PortalPlacement.UpdatePlacementGates(player);
        PortalPlacement.TickVfx(dt);
        SyncLockShoot();
        if (ActiveKind == WeaponKind.PortalGun && !Ring.IsOpen && !WeaponInput.IsConsoleBlocked(context))
            weapons[active].UpdateWeapon(context, player, context.RenderFrameWeaponInput, dt);
        PresentViewModel(context);
    }

    private void PresentViewModel(GameContext context)
    {
        // Unity ViewModelPass rebuilds its render list every frame; portal RTs never receive these overlays.
        context.Rendering.Main.Overlays.Clear();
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

        void Add(uint id, Vector3 local, Vector3 scale, Vector4 colour)
        {
            var world = camera.Position + Vector3.Transform(local, camera.Rotation);
            context.Rendering.Main.Overlays.Add(new SceneOverlay(
                new SceneObject
                {
                    Id = id,
                    Name = "ViewModel " + ActiveKind,
                    Position = world,
                    Rotation = camera.Rotation,
                    Scale = scale,
                    Mesh = "cube",
                    Visible = true,
                    Material = new LitMaterial { BaseColor = colour, Smoothness = .35f }
                },
                view,
                Unlit: true));
        }

        Add(ViewModelIdBase, offset, new Vector3(.09f, .10f, .42f), bodyColor);
        Add(ViewModelIdBase + 1, offset + new Vector3(0f, .015f, .31f), new Vector3(.05f, .05f, .24f),
            new Vector4(bodyColor.X * .7f, bodyColor.Y * .7f, bodyColor.Z * .7f, 1f));
        if (ActiveKind == WeaponKind.PortalGun)
        {
            Add(ViewModelIdBase + 2, offset + new Vector3(-.045f, .04f, .12f), new Vector3(.018f, .025f, .08f), new Vector4(.2f, .5f, 1f, 1f));
            Add(ViewModelIdBase + 3, offset + new Vector3(.045f, .04f, .12f), new Vector3(.018f, .025f, .08f), new Vector4(1f, .55f, .12f, 1f));
        }
        else
            Add(ViewModelIdBase + 2, offset + new Vector3(0f, .045f, .12f), new Vector3(.03f, .025f, .08f),
                new Vector4(MathF.Min(1f, bodyColor.X * 1.4f), MathF.Min(1f, bodyColor.Y * 1.4f), MathF.Min(1f, bodyColor.Z * 1.4f), 1f));
    }

    public void FixedUpdate(GameContext context, SourcePlayer player, InputState input, float dt)
    {
        context.WeaponRingMenuOpen = Ring.IsOpen;
        bool inputBlocked = WeaponInput.IsConsoleBlocked(context);
        if (PressedKey(input, "D1", "Digit1")) { Select(0); Ring.Close(); }
        if (PressedKey(input, "D2", "Digit2")) { Select(1); Ring.Close(); }
        if (PressedKey(input, "D3", "Digit3")) { Select(2); Ring.Close(); }
        if (input.Pressed.Contains("MouseWheelUp")) CycleNext();

        if (Ring.IsOpen)
        {
            if (PressedKey(input, "Tab") || PressedKey(input, "Escape"))
                Ring.Close();
            else if ((input.PrimaryFirePressed || input.Pressed.Contains("MouseLeft")) &&
                context.Presentation is { Width: > 0, Height: > 0 } host)
                Ring.TryActivatePrimary(width: host.Width, height: host.Height);
            foreach (var weapon in weapons)
                weapon.SampleInput(input, consoleInputBlocked: true);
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