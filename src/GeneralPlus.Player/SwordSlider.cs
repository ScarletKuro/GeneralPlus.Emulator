// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Player;

/// <summary>
/// The chosen sword at the device's right side, dragged to the left into it. The web interface's
/// SwordControl.razor draws the same picture.
/// </summary>
internal sealed class SwordSlider : AccessorySlider
{
    // The picture is drawn on a grid this wide and shown larger.
    private const double GridWidth = 228;
    private const double Scale = 300 / GridWidth;
    private static readonly IPen Outline = new Pen(Brush.Parse("#8D99AD"), 1.2);
    private static readonly IPen Slit = new Pen(Brush.Parse("#0B111B"), 3);
    private static readonly Geometry Blade = Geometry.Parse("M158 23 H51 L39 32 Q38 37 43 37 H158 Z");
    private SwordIdentity _sword;

    /// <summary>
    /// A slider of <paramref name="maximum"/> steps showing <paramref name="sword"/>, calling
    /// <paramref name="move"/> with a depth and whether the sword was let go there.
    /// </summary>
    public SwordSlider(SwordIdentity sword, int maximum, Action<int, bool> move)
        : base(new Size(300, 60 * Scale), new Vector(-118 * Scale, 0), maximum, move)
    {
        _sword = sword;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    /// <inheritdoc/>
    protected override bool HasAccessory => true;

    /// <summary>Show a sword at a depth.</summary>
    public void Show(SwordIdentity sword, int depth)
    {
        if (!ReferenceEquals(_sword, sword))
        {
            _sword = sword;
            InvalidateVisual();
        }
        ShowDepth(depth);
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        // The whole picture takes the pointer, not only the sword.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        using (context.PushTransform(Matrix.CreateScale(Scale, Scale)))
        {
            context.DrawRectangle(Device, DeviceEdge, new RoundedRect(new Rect(1, 3, 34, 54), 10));
            context.DrawRectangle(Slot, Edge, new RoundedRect(new Rect(30, 19, 6, 22), 3));
        }
        using (context.PushClip(new Rect(35 * Scale, 0, Width, Height)))
        using (context.PushTransform(Matrix.CreateScale(Scale, Scale) * Position))
        {
            DrawSword(context);
        }
    }

    private void DrawSword(DrawingContext context)
    {
        context.DrawGeometry(Brush.Parse(_sword.Blade), Outline, Blade);
        for (int slit = 0; slit < 9; slit++)
        {
            context.DrawLine(Slit, new Point(64 + 10 * slit, 27), new Point(64 + 10 * slit, 33));
        }
        context.DrawRectangle(Brush.Parse(_sword.Handle), Outline, new RoundedRect(new Rect(158, 22, 66, 16), 4));
        IBrush wrap = Brush.Parse(_sword.Wrap);
        for (int diamond = 0; diamond < 4; diamond++)
        {
            DrawDiamond(context, wrap, new Point(171 + 12 * diamond, 30), 5, 5.5);
        }
        if (_sword.Guard is { } guard)
        {
            context.DrawRectangle(Brush.Parse(guard), Outline, new RoundedRect(new Rect(155, 15, 7, 30), 3));
        }
    }

    /// <summary>Draw one diamond of the pattern on a handle.</summary>
    public static void DrawDiamond(DrawingContext context, IBrush brush, Point center, double width, double height)
    {
        var points = new Point[] { center + new Point(-width, 0), center + new Point(0, -height), center + new Point(width, 0), center + new Point(0, height) };
        context.DrawGeometry(brush, null, new PolylineGeometry(points, isFilled: true));
    }
}
