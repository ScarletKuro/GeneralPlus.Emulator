// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Hosting;
using GeneralPlus.Interface.Components;

namespace GeneralPlus.Interface;

// Linking the device with another player's.
public partial class EmulatorApp
{
    private bool _linkOpen;
    private LinkDialog? _link;

    // The page's own, except where the host's reach further.
    private ITextSharing? Texts => Host.TextSharing ?? _interface;

    // The game runs on: a link is made while both players find their way to the game's own link.
    private async Task ShowLinkAsync()
    {
        if (DialogOpen || _link is null || _interface is null)
        {
            return;
        }
        _linkOpen = true;
        Client.ReleaseController();
        try
        {
            _link.Restart();
            await _interface.ShowLinkAsync();
        }
        finally
        {
            _linkOpen = false;
        }
    }
}
