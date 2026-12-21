// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;

namespace GeneralPlus.Core.Tests;

internal sealed class I2cTestMaster(Action<bool, bool> setLines, Func<bool> readData)
{
    internal I2cTestMaster(Gpl951xx machine)
        : this((clock, data) =>
        {
            machine.Bus.Write(0x7889, clock ? (ushort)0x2000 : (ushort)0);
            machine.Bus.Write(0x788a, data ? (ushort)0x2000 : (ushort)0x6000);
        }, () => (machine.Bus.Read(0x7888) & 0x4000) != 0)
    {
    }

    public void Start()
    {
        setLines(false, true);
        setLines(true, true);
        setLines(true, false);
        setLines(false, false);
    }

    public void Stop()
    {
        setLines(false, false);
        setLines(true, false);
        setLines(true, true);
    }

    public bool Write(byte value)
    {
        for (int bit = 7; bit >= 0; bit--)
        {
            bool data = (value & (1 << bit)) != 0;
            setLines(false, data);
            setLines(true, data);
            setLines(false, data);
        }
        setLines(false, true);
        setLines(true, true);
        bool acknowledged = !readData();
        setLines(false, true);
        return acknowledged;
    }

    public byte Read(bool acknowledge = false)
    {
        int value = 0;
        for (int bit = 0; bit < 8; bit++)
        {
            setLines(false, true);
            setLines(true, true);
            value = (value << 1) | (readData() ? 1 : 0);
            setLines(false, true);
        }
        setLines(false, !acknowledge);
        setLines(true, !acknowledge);
        setLines(false, !acknowledge);
        setLines(false, true);
        return (byte)value;
    }
}
