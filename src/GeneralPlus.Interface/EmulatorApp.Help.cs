// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using GeneralPlus.Hosting;

namespace GeneralPlus.Interface;

// The help dialog.
public partial class EmulatorApp
{
    private bool _helpOpen;

    private DeviceHelp? Help => Client.Controls is { } controls ? DeviceHelp.For(controls, Client.CanLink) : null;

    // The touch controls have no sword, stick selection or gestures.
    private bool HelpNeedsKeyboard => Client.Controls is { Kind: ControlKind.Sword or ControlKind.Motion }
        or { Selector.Encoder: not null };

    private async Task ShowHelpAsync()
    {
        if (_helpOpen || _profilePickerOpen || _restarting || Client.Controls is null || _interface is null)
        {
            return;
        }
        _helpOpen = true;
        bool paused = Client.Paused;
        Client.SetPaused(true);
        try
        {
            await _interface.ShowHelpAsync();
        }
        finally
        {
            Client.SetPaused(paused);
            _helpOpen = false;
        }
    }
}
