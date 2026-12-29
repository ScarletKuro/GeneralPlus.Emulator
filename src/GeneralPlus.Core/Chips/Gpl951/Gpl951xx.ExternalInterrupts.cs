// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Chips.Gpl951;

public sealed partial class Gpl951xx
{
    private void UpdateExternalInterrupts(int port, ushort previous)
    {
        int source;
        ushort pin;
        if (port is 0 or 4 && (_memory[0x7865 + (port * 8)] & 4) != 0)
        {
            source = 0;
            pin = 1;
        }
        else if (port == 5 && (_memory[0x788d] & 0x10) != 0)
        {
            source = 1;
            pin = 0x8000;
        }
        else
        {
            return;
        }

        if (((previous ^ Buttons[port]) & pin) == 0
            || (_memory[0x7862 + (port * 8)] & pin) != 0
            || (_memory[0x78a6] & (1 << source)) == 0)
        {
            return;
        }
        bool rising = (Buttons[port] & pin) != 0;
        bool risingSelected = (_memory[0x78a6] & (0x10 << source)) != 0;
        if (rising == risingSelected)
        {
            _memory[0x78a0] |= (ushort)(1 << source);
            UpdateInterrupts();
        }
    }
}
