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

    public bool TryActivatePrimary(Vector2? screen = null, int width = 0, int height = 0)
    {
        var at = screen ?? pointer;
        int w = width > 0 ? width : viewWidth;
        int h = height > 0 ? height : viewHeight;
        if (activeChild != null) return activeChild.TryActivatePrimary(at, w, h);
        int index = ActiveElementIndex(at, w, h);
        if (index < 0 || index >= SegmentCount) return false;
        if (index >= Elements.Count) return false;
        var element = Elements[index];
        if (element.NextRing != null)
        {
            activeChild = new RingMenu(element.NextRing, this) { isOpen = true };
            activeChild.OnPointerMove(at, w, h);
            return true;
        }
        if (element.Trigger) element.Events?.Invoke();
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
        // Unity RingMenu.Update: pixel offset from canvas centre (must multiply by width/height so 16:9 doesn't skew angles).
        float dx = (viewportNormalized.X - .5f) * width;
        float dyUp = (.5f - viewportNormalized.Y) * height;
        var dir = new Vector2(dx, dyUp);
        if (dir.LengthSquared() < 1e-6f) return -1;
        dir = Vector2.Normalize(dir);
        // Unity Vector3.SignedAngle(up, dir, forward): right = -90°. Then NormalizeAngle negates.
        float signed = -MathF.Atan2(dir.X, dir.Y) * (180f / MathF.PI);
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
        RingCakePiece.DrawRingBase(output, viewWidth, viewHeight, SegmentCount, Elements.Count, hoverIndex);

        for (int i = 0; i < SegmentCount; i++)
        {
            if (i < Elements.Count && Elements[i].Icon is { } icon)
            {
                RingCakePiece.DrawIcon(output, viewWidth, viewHeight, i, SegmentCount, icon, Vector4.One);
            }
            else
                RingCakePiece.DrawEmptyIcon(output, viewWidth, viewHeight, i, SegmentCount);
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
        host.PointerCapture = true;
        host.PointerClickOnRelease = false;
        host.PointerMove = p => OnPointerMove(p, host.Width, host.Height);
        OnPointerMove(pointer, host.Width, host.Height);
        activeChild?.Present(context);
    }
}