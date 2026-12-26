// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Hosting;

namespace GeneralPlus.Mobile;

// Game controllers, which the activity reads.
internal sealed partial class AndroidEmulatorHost
{
    public void OnController(ControllerState state) => Events?.OnController(state);

    public void OnControllerConnected(bool connected) => Events?.OnControllerConnected(connected);
}
