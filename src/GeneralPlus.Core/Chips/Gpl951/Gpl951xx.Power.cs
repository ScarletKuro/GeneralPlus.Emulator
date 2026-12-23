// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Chips.Gpl951;

public sealed partial class Gpl951xx
{
    /// <summary>Level of the dedicated power-controller key input, independent of the board's GPIO wiring.</summary>
    public bool PowerKeyPressed { get; private set; }

    /// <summary>Press or release the power key; a press while sleeping restarts the system from reset.</summary>
    /// <param name="pressed">True while the key is held.</param>
    public void SetPowerKey(bool pressed)
    {
        if (pressed && !PowerKeyPressed && Sleeping)
        {
            // A dedicated power-key edge starts the suspended system from
            // reset. Flash and battery-backed RTC survive, and the board keeps
            // driving the input pins, so held buttons stay held.
            ushort[] levels = [.. Buttons];
            Reset();
            levels.CopyTo(Buttons, 0);
        }
        PowerKeyPressed = pressed;
    }
}
