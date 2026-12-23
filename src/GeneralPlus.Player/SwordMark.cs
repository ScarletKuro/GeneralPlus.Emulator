// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Player;

/// <summary>A sword's handle, small, to tell the swords apart in their list.</summary>
internal sealed class SwordMark : Control
{
    private static readonly IPen Outline = new Pen(Brush.Parse("#8D99AD"), 1);
    private readonly SwordIdentity _sword;

    /// <summary>The mark of <paramref name="sword"/>.</summary>
    public SwordMark(SwordIdentity sword)
    {
        _sword = sword;
        Width = 12;
        Height = 26;
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        context.DrawRectangle(Brush.Parse(_sword.Handle), Outline, new RoundedRect(new Rect(1, 1, 10, 24), 3));
        IBrush wrap = Brush.Parse(_sword.Wrap);
        SwordSlider.DrawDiamond(context, wrap, new Point(6, 8), 3, 4.5);
        SwordSlider.DrawDiamond(context, wrap, new Point(6, 18), 3, 4.5);
    }
}
