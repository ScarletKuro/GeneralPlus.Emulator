// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951xx;

namespace GeneralPlus.Core.Tests;

internal sealed class I2cTestMaster(Gpl951xx machine)
{
    public void Start()
    {
        SetLines(false, true);
        SetLines(true, true);
        SetLines(true, false);
        SetLines(false, false);
    }

    public void Stop()
    {
        SetLines(false, false);
        SetLines(true, false);
        SetLines(true, true);
    }

    public bool Write(byte value)
    {
        for (int bit = 7; bit >= 0; bit--)
        {
            bool data = (value & (1 << bit)) != 0;
            SetLines(false, data);
            SetLines(true, data);
            SetLines(false, data);
        }
        SetLines(false, true);
        SetLines(true, true);
        bool acknowledged = (machine.Bus.Read(0x7888) & 0x4000) == 0;
        SetLines(false, true);
        return acknowledged;
    }

    public byte Read(bool acknowledge = false)
    {
        int value = 0;
        for (int bit = 0; bit < 8; bit++)
        {
            SetLines(false, true);
            SetLines(true, true);
            value = (value << 1) | ((machine.Bus.Read(0x7888) >> 14) & 1);
            SetLines(false, true);
        }
        SetLines(false, !acknowledge);
        SetLines(true, !acknowledge);
        SetLines(false, !acknowledge);
        SetLines(false, true);
        return (byte)value;
    }

    private void SetLines(bool clock, bool data)
    {
        machine.Bus.Write(0x7889, clock ? (ushort)0x2000 : (ushort)0);
        machine.Bus.Write(0x788a, data ? (ushort)0x2000 : (ushort)0x6000);
    }
}
