// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Controls;

namespace GeneralPlus.Player;

/// <summary>Sets how loud games play.</summary>
internal sealed partial class VolumePanel : UserControl
{
    public VolumePanel()
    {
        InitializeComponent();
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        // Moving the slider only changes the sound; the level it was left at is kept.
        (DataContext as PlayerViewModel)?.RememberVolume();
        base.OnDetachedFromVisualTree(e);
    }
}
