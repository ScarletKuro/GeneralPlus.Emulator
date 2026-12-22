// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace GeneralPlus.Player;

/// <summary>A line icon drawn on a 24 by 24 grid in the text colour, as in the web interface.</summary>
internal sealed partial class AppIcon : Control
{
    private const double Grid = 24;

    /// <summary>The stroked outline.</summary>
    [GeneratedStyledProperty]
    public partial Geometry? Lines { get; set; }

    /// <summary>Solid parts, if any.</summary>
    [GeneratedStyledProperty]
    public partial Geometry? Fill { get; set; }

    /// <summary>The outline's width on the icon's grid.</summary>
    [GeneratedStyledProperty(DefaultValue = 1.7)]
    public partial double LineWidth { get; set; }

    static AppIcon()
    {
        AffectsRender<AppIcon>(LinesProperty, FillProperty, LineWidthProperty, TextElement.ForegroundProperty);
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        IBrush? brush = TextElement.GetForeground(this);
        double scale = Math.Min(Bounds.Width, Bounds.Height) / Grid;
        using (context.PushTransform(Matrix.CreateScale(scale, scale)))
        {
            if (Lines is { } lines)
            {
                context.DrawGeometry(null, new Pen(brush, LineWidth, null, PenLineCap.Round, PenLineJoin.Round), lines);
            }
            if (Fill is { } fill)
            {
                context.DrawGeometry(brush, null, fill);
            }
        }
    }
}
