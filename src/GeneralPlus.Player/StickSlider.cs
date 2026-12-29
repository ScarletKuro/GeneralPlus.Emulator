// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;

namespace GeneralPlus.Player;

/// <summary>
/// The chosen stick over the device's slot, dragged down into it. The web interface's
/// StickControl.razor draws the same picture.
/// </summary>
internal sealed class StickSlider : AccessorySlider
{
    private static readonly IPen Outline = new Pen(Brush.Parse("#8D99AD"), 1.5, new DashStyle([2, 2], 0));
    private Color? _color;

    /// <summary>
    /// A slider of <paramref name="maximum"/> steps, calling <paramref name="move"/> with a depth
    /// and whether the stick was let go there.
    /// </summary>
    public StickSlider(int maximum, Action<int, bool> move)
        : base(new Size(72, 150), new Vector(0, 78), maximum, move)
    {
    }

    /// <inheritdoc/>
    protected override bool HasAccessory => _color is not null;

    /// <summary>Show a stick of this colour, or an empty slot without one, at a depth.</summary>
    public void Show(Color? color, int depth)
    {
        if (_color != color)
        {
            _color = color;
            Cursor = color is null ? null : new Cursor(StandardCursorType.Hand);
            InvalidateVisual();
        }
        ShowDepth(depth);
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        // The whole picture takes the pointer, not only the stick.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        context.DrawRectangle(Device, DeviceEdge, new RoundedRect(new Rect(3, 122, 66, 27), 11));
        context.DrawEllipse(Slot, Edge, new Point(36, 123), 15, 4);
        using (context.PushClip(new Rect(0, -2, Width, 125)))
        using (context.PushTransform(Position))
        {
            DrawStick(context);
        }
    }

    private void DrawStick(DrawingContext context)
    {
        IBrush? fill = _color is { } color ? new SolidColorBrush(color) : null;
        IPen outline = _color is { } own ? new Pen(new SolidColorBrush(Darker(own)), 1.5) : Outline;
        context.DrawEllipse(null, fill is null ? Outline : new Pen(fill, 3), new Point(36, 7), 4.5, 4.5);
        // An outline's shaft starts below the head, as it would show through.
        double shaft = fill is null ? 44 : 36;
        context.DrawRectangle(fill, outline, new RoundedRect(new Rect(27, shaft, 18, 114 - shaft), 7));
        context.DrawEllipse(fill, outline, new Point(36, 27), 17, 17);
        for (int ridge = 0; fill is not null && ridge < 4; ridge++)
        {
            context.DrawLine(outline, new Point(32, 82 + (6 * ridge)), new Point(40, 82 + (6 * ridge)));
        }
    }

    private static Color Darker(Color color)
    {
        return Color.FromRgb((byte)(color.R * 0.62), (byte)(color.G * 0.62), (byte)(color.B * 0.62));
    }
}
