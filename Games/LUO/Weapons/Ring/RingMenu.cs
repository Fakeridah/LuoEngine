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
    private int viewWidth;
    private int viewHeight;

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

    public void OnPointerMove(Vector2 viewportNormalized, int width, int height)
    {
        pointer = viewportNormalized;
        viewWidth = width;
        viewHeight = height;
        if (activeChild != null) { activeChild.OnPointerMove(viewportNormalized, width, height); return; }
        hoverIndex = ActiveElementIndex(viewportNormalized, width, height);
    }

    public bool TryActivatePrimary(Vector2? screen = null)
    {
        var at = screen ?? pointer;
        if (activeChild != null) return activeChild.TryActivatePrimary(at);
        int index = ActiveElementIndex(at, viewWidth, viewHeight);
        if (index < 0 || index >= SegmentCount) return false;
        if (index >= Elements.Count) return false;
        var element = Elements[index];
        if (element.NextRing != null)
        {
            activeChild = new RingMenu(element.NextRing, this) { isOpen = true };
            activeChild.OnPointerMove(at, viewWidth, viewHeight);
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

    public int ActiveElementIndex(Vector2 viewportNormalized, int width, int height)
    {
        if (width <= 0 || height <= 0 || !RingMenuLayout.IsFinitePointer(viewportNormalized)) return -1;
        var design = RingMenuLayout.PointerInDesign(viewportNormalized, width, height);
        float dx = design.X - RingMenuLayout.Center;
        float dyUp = RingMenuLayout.Center - design.Y;
        float dist = MathF.Sqrt(dx * dx + dyUp * dyUp);
        if (dist < RingMenuLayout.InnerRadius || dist > RingMenuLayout.OuterRadius * 1.02f) return -1;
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

    public void Draw(GameContext context)
    {
        if (!isOpen && activeChild == null) return;
        if (activeChild != null) { activeChild.Draw(context); return; }
        var host = context.Presentation;
        if (host is not { Width: > 0, Height: > 0 }) return;
        viewWidth = host.Width;
        viewHeight = host.Height;

        var output = context.Rendering.Main;

        for (int i = 0; i < SegmentCount; i++)
        {
            if (i >= Elements.Count || !Elements[i].HasCakePiece) continue;
            bool hot = i == hoverIndex;
            var color = hot ? new Vector4(1, 1, 1, .75f) : new Vector4(1, 1, 1, .5f);
            RingCakePiece.Draw(output, RingMenuLayout.Center, RingMenuLayout.Center, RingMenuLayout.InnerRadius,
                RingMenuLayout.OuterRadius, i, SegmentCount, GapWidthDegree, color);
            if (Elements[i].Icon is { } icon)
                RingCakePiece.DrawIcon(output, RingMenuLayout.Center, RingMenuLayout.Center, RingMenuLayout.IconRadius,
                    i, SegmentCount, icon);
        }
    }

    public void Present(GameContext context)
    {
        if (!IsOpen) return;
        var host = context.Presentation;
        if (host is not { Width: > 0, Height: > 0 }) return;
        viewWidth = host.Width;
        viewHeight = host.Height;
        host.Enabled = true;
        host.MenuVisible = true;
        host.PointerClickOnRelease = false;
        host.PointerMove = p => OnPointerMove(p, host.Width, host.Height);
        OnPointerMove(pointer, host.Width, host.Height);
        activeChild?.Present(context);
    }
}