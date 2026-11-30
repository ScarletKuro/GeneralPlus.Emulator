// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Hardware;

public sealed partial class Gpl951xx
{
    // Dedicated power-controller input, independent of the board's GPIO wiring.
    public bool PowerKeyPressed { get; private set; }

    public void SetPowerKey(bool pressed)
    {
        if (pressed && !PowerKeyPressed && Sleeping)
        {
            // A dedicated power-key edge starts the suspended system from
            // reset. Flash and battery-backed RTC survive.
            Reset();
        }
        PowerKeyPressed = pressed;
    }
}
