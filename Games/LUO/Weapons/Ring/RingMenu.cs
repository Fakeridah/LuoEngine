using System.Numerics;
using Luo.Engine;

namespace LUO.Game.Weapons.Ring;

/// <summary>Port of Unity <c>RingMenu.cs</c> (8 segments, mouse angle, LMB pick, NextRing).</summary>
public sealed class RingMenu
{
    public int SegmentCount { get; } = 8;
    public float GapWidthDegree { get; } = 1f;
    public List<RingElement> Elements { get; }
    public RingMenu? Parent { get; private set; }

    private RingMenu? activeChild;
    private bool isOpen;
    private int hoverIndex = -1;
    private Vector2 pointer = new(.5f, .5f);

    private const float CenterX = .5f;
    private const float CenterY = .5f;
    private const float OuterRadius = .38f;
    private const float InnerRadius = .14f;
    private const float IconRadius = OuterRadius * .725f;

    public RingMenu(Ring ring, RingMenu? parent = null)
    {
        Elements = ring.Elements;
        Parent = parent;
    }

    public bool IsOpen => isOpen || activeChild?.IsOpen == true;
    public int HoverIndex => activeChild?.hoverIndex ?? hoverIndex;

    public void Open()
    {
        isOpen = true;
        activeChild = null;
        pointer = new(.5f, .5f);
        hoverIndex = -1;
    }

    public void Close()
    {
        isOpen = false;
        activeChild?.Close();
        activeChild = null;
        Parent?.RestoreFromChild();
    }

    private void RestoreFromChild() => activeChild = null;

    public void OnPointerMove(Vector2 normalizedScreen)
    {
        pointer = normalizedScreen;
        if (activeChild != null) { activeChild.OnPointerMove(normalizedScreen); return; }
        hoverIndex = ActiveElementIndex(normalizedScreen);
    }

    public bool TryActivatePrimary()
    {
        if (activeChild != null) return activeChild.TryActivatePrimary();
        int index = hoverIndex;
        if (index < 0 || index >= SegmentCount) return false;
        if (index >= Elements.Count) return false;
        var element = Elements[index];
        if (element.NextRing != null)
        {
            activeChild = new RingMenu(element.NextRing, this) { isOpen = true };
            activeChild.OnPointerMove(pointer);
            return true;
        }
        if (element.Trigger)
            element.Events?.Invoke();
        CloseEntire();
        return true;
    }

    private void CloseEntire()
    {
        for (var p = this; p != null; p = p.Parent)
            p.isOpen = false;
        activeChild = null;
    }

    public static float NormalizeAngle(float a) => (-a + 360f) % 360f;

    /// <summary>Unity <c>Update</c> hit test: SignedAngle(up, mouse-center, forward) - step/2.</summary>
    public int ActiveElementIndex(Vector2 normalizedScreen)
    {
        float dx = normalizedScreen.X - CenterX;
        float dyUp = CenterY - normalizedScreen.Y;
        float dist = MathF.Sqrt(dx * dx + dyUp * dyUp);
        if (dist < InnerRadius || dist > OuterRadius * 1.02f) return -1;
        var dir = new Vector2(dx, dyUp);
        if (dir.LengthSquared() < 1e-12f) return -1;
        dir = Vector2.Normalize(dir);
        float signed = MathF.Atan2(dir.X, dir.Y) * (180f / MathF.PI);
        float stepLength = 360f / SegmentCount;
        float mouseAngle = NormalizeAngle(signed - stepLength / 2f);
        int index = (int)(mouseAngle / stepLength);
        if (index < 0 || index >= SegmentCount) return -1;
        return index;
    }

    public void InitPiece() { }

    public void Draw(GameContext context)
    {
        if (!isOpen && activeChild == null) return;
        if (activeChild != null) { activeChild.Draw(context); return; }

        var output = context.Rendering.Main;
        float fillAmount = 1f / SegmentCount - GapWidthDegree / 360f;
        float step = 360f / SegmentCount;

        for (int i = 0; i < SegmentCount; i++)
        {
            float rotZ = -step / 2f + GapWidthDegree / 2f - i * step;
            bool hot = i == hoverIndex && i < Elements.Count;
            var color = hot ? new Vector4(1, 1, 1, .75f) : new Vector4(1, 1, 1, .5f);
            RingCakePiece.Draw(output, CenterX, CenterY, InnerRadius, OuterRadius, i, SegmentCount,
                GapWidthDegree, rotZ, fillAmount, color);
            if (i < Elements.Count && Elements[i].Icon is { } icon)
                RingCakePiece.DrawIcon(output, CenterX, CenterY, IconRadius, i, SegmentCount, icon);
        }
    }

    public void Present(GameContext context)
    {
        if (!IsOpen) return;
        var host = context.Presentation;
        if (host is not { Width: > 0, Height: > 0 }) return;
        host.Enabled = true;
        host.MenuVisible = true;
        host.PointerClickOnRelease = false;
        host.PointerMove = OnPointerMove;
        OnPointerMove(pointer);
        activeChild?.Present(context);
    }
}