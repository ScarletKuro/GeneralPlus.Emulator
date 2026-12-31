// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Player;

/// <summary>
/// An accessory: a faceted gem, a cover with a window for the face and two paws, a bat, a racket or a
/// golf club; or the dashed outline of an empty slot, as in the web interface (AccessoryShape.razor).
/// </summary>
internal sealed class AccessoryShape : Control
{
    private static readonly Color Accent = Color.Parse("#A7C3FF");
    private static readonly Color Muted = Color.Parse("#8D99AD");
    private static readonly Color Window = Color.Parse("#0B111B");
    private static readonly Geometry CoverBody = Geometry.Parse("M16 2.5C24.5 2.5 29 9.5 29 17.5S24 30 16 30 3 25.5 3 17.5 7.5 2.5 16 2.5Z");
    private static readonly Geometry CoverWindow = Geometry.Parse("M16 7.5c5 0 7.5 2.4 7.5 5.6S21 18.7 16 18.7 8.5 16.3 8.5 13.1 11 7.5 16 7.5Z");
    private static readonly Geometry CoverPaws = Geometry.Parse("M8 24a3.4 2.4 0 1 0 6.8 0a3.4 2.4 0 1 0-6.8 0M17.2 24a3.4 2.4 0 1 0 6.8 0a3.4 2.4 0 1 0-6.8 0");
    private static readonly Geometry GemBody = Geometry.Parse("M9 5h14l6 7-13 16L3 12Z");
    private static readonly Geometry Facets = Geometry.Parse("M3 12h26M9 5l4 7 3-7 3 7 4-7M13 12l3 16 3-16");
    private static readonly Geometry Shine = Geometry.Parse("M10 8.5 8 11.5");
    private static readonly Geometry BatBody = Geometry.Parse("M24.5 2.5a3.6 3.6 0 0 1 5 5L16 21l-6.5 5-3.5-3.5L11 16Z");
    private static readonly Geometry BatGrip = Geometry.Parse("M4 24l4 4");
    private static readonly Geometry RacketBody = Geometry.Parse("M20 2.5a9.5 9.5 0 1 1-6.5 16.4L6.5 28 4 25.5 11.8 17A9.5 9.5 0 0 1 20 2.5Z");
    private static readonly Geometry RacketStrings = Geometry.Parse("M20 2.5v19M10.5 12h19M15 4.5v15M25 4.5v15M12.5 7h15M12.5 17h15");
    private static readonly Geometry ClubBody = Geometry.Parse("M25 2l2.6 1.2L18 23c.5 4-2 6.5-6 6.5H5.5C3.5 29.5 3 27.5 4.5 26c3-2.8 7-4 10.5-4Z");
    private static readonly Geometry ClubFace = Geometry.Parse("M7 27h7");
    private string _shape = SelectorProfile.GemShape;
    private Color _color = Accent;
    private bool _empty;

    /// <summary>Show an accessory of a shape and colour, by default the interface's accent, or an empty slot.</summary>
    public void Show(string shape, string? color, bool empty)
    {
        _shape = shape;
        _color = color is not null && Color.TryParse(color, out Color parsed) ? parsed : Accent;
        _empty = empty;
        InvalidateVisual();
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        (Geometry body, Geometry details) = _shape switch
        {
            SelectorProfile.CoverShape => (CoverBody, CoverPaws),
            SelectorProfile.BatShape => (BatBody, BatGrip),
            SelectorProfile.RacketShape => (RacketBody, RacketStrings),
            SelectorProfile.ClubShape => (ClubBody, ClubFace),
            _ => (GemBody, Facets)
        };
        double scale = Math.Min(Bounds.Width, Bounds.Height) / 32;
        using (context.PushTransform(Matrix.CreateScale(scale, scale)))
        {
            if (_empty)
            {
                context.DrawGeometry(null, new Pen(new SolidColorBrush(Muted), 1.4, new DashStyle([2.1, 1.8], 0)), body);
                return;
            }
            context.DrawGeometry(new SolidColorBrush(_color), Outline(Mix(_color, Colors.Black, 0.55), 1.4), body);
            if (_shape == SelectorProfile.CoverShape)
            {
                context.DrawGeometry(new SolidColorBrush(Window), null, CoverWindow);
                context.DrawGeometry(null, Outline(Mix(_color, Colors.Black, 0.55), 1.2), details);
                return;
            }
            context.DrawGeometry(null, Outline(Mix(_color, Colors.White, 0.6), 1, 0.75), details);
            if (_shape == SelectorProfile.GemShape)
            {
                context.DrawGeometry(null, Outline(Colors.White, 1.6, 0.85), Shine);
            }
        }
    }

    private static Pen Outline(Color color, double width, double opacity = 1)
    {
        return new Pen(new SolidColorBrush(color, opacity), width, null, PenLineCap.Round, PenLineJoin.Round);
    }

    private static Color Mix(Color color, Color other, double share)
    {
        return Color.FromRgb(Part(color.R, other.R), Part(color.G, other.G), Part(color.B, other.B));

        byte Part(byte from, byte to) => (byte)Math.Round((from * share) + (to * (1 - share)));
    }
}
