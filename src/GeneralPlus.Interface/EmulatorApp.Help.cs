// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using GeneralPlus.Hosting;

namespace GeneralPlus.Interface;

// The help dialog.
public partial class EmulatorApp
{
    private bool _helpOpen;

    private DeviceHelp? Help => Client.Controls is { } controls ? DeviceHelp.For(controls, Client.CanLink) : null;

    // The touch controls have no gestures.
    private bool HelpNeedsKeyboard => Client.Controls is { Kind: ControlKind.Motion };

    // One dialog at a time.
    private bool DialogOpen => _helpOpen || _cardsOpen || _linkOpen || _profilePickerOpen || _confirming;

    private async Task ShowHelpAsync()
    {
        if (DialogOpen || Client.Controls is null || _interface is null)
        {
            return;
        }
        _helpOpen = true;
        Client.ReleaseController();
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
