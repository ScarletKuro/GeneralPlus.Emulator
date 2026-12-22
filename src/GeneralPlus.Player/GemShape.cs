// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace GeneralPlus.Player;

/// <summary>A faceted gem, or the dashed outline of an empty slot, as in the web interface (GemShape.razor).</summary>
internal sealed class GemShape : Control
{
    private static readonly Color Accent = Color.Parse("#A7C3FF");
    private static readonly Color Muted = Color.Parse("#8D99AD");
    private static readonly Geometry Body = Geometry.Parse("M9 5h14l6 7-13 16L3 12Z");
    private static readonly Geometry Facets = Geometry.Parse("M3 12h26M9 5l4 7 3-7 3 7 4-7M13 12l3 16 3-16");
    private static readonly Geometry Shine = Geometry.Parse("M10 8.5 8 11.5");
    private Color _color = Accent;
    private bool _empty;

    /// <summary>Show a gem of a colour, by default the interface's accent, or an empty slot.</summary>
    public void Show(string? color, bool empty)
    {
        _color = color is not null && Color.TryParse(color, out Color parsed) ? parsed : Accent;
        _empty = empty;
        InvalidateVisual();
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        double scale = Math.Min(Bounds.Width, Bounds.Height) / 32;
        using (context.PushTransform(Matrix.CreateScale(scale, scale)))
        {
            if (_empty)
            {
                context.DrawGeometry(null, new Pen(new SolidColorBrush(Muted), 1.4, new DashStyle([2.1, 1.8], 0)), Body);
                return;
            }
            context.DrawGeometry(new SolidColorBrush(_color), Outline(Mix(_color, Colors.Black, 0.55), 1.4), Body);
            context.DrawGeometry(null, Outline(Mix(_color, Colors.White, 0.6), 1, 0.75), Facets);
            context.DrawGeometry(null, Outline(Colors.White, 1.6, 0.85), Shine);
        }
    }

    private static Pen Outline(Color color, double width, double opacity = 1)
    {
        return new Pen(new SolidColorBrush(color, opacity), width, null, PenLineCap.Round, PenLineJoin.Round);
    }

    private static Color Mix(Color color, Color other, double share)
    {
        return Color.FromRgb(Part(color.R, other.R), Part(color.G, other.G), Part(color.B, other.B));

        byte Part(byte from, byte to) => (byte)Math.Round(from * share + to * (1 - share));
    }
}
