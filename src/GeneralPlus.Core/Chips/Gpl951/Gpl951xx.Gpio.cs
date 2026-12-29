// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Chips.Gpl951;

public sealed partial class Gpl951xx
{
    private int _displaySyncPort = -1;
    private int _displaySyncBit;
    private bool _displaySyncActiveLow;

    private readonly ushort[] _inputDefaults =
    [
        ushort.MaxValue, ushort.MaxValue, ushort.MaxValue,
        ushort.MaxValue, ushort.MaxValue, ushort.MaxValue
    ];

    /// <summary>Board straps and inactive host input levels persist across a processor reset.</summary>
    public void SetInputDefaults(ReadOnlySpan<ushort> levels)
    {
        if (levels.Length != Buttons.Length)
        {
            throw new ArgumentException("Supply one inactive level for each of the six GPIO ports.", nameof(levels));
        }
        levels.CopyTo(_inputDefaults);
        levels.CopyTo(Buttons);
    }

    /// <summary>Change one physical board contact without making held buttons reset defaults.</summary>
    public void SetInputDefault(int port, int bit, bool high)
    {
        if (port is < 0 or > 5 || bit is < 0 or > 15)
        {
            throw new ArgumentOutOfRangeException(nameof(port));
        }
        ushort mask = (ushort)(1 << bit);
        _inputDefaults[port] = high ? (ushort)(_inputDefaults[port] | mask) : (ushort)(_inputDefaults[port] & ~mask);
        SetButton(0, !high, port, bit);
    }

    /// <summary>Connect the display's vertical blank signal to a board GPIO, or pass -1 to disconnect.</summary>
    public void ConfigureDisplaySync(int port = -1, int bit = 0, bool activeLow = false)
    {
        if (port is < -1 or > 5 || bit is < 0 or > 15)
        {
            throw new ArgumentOutOfRangeException(nameof(port));
        }
        _displaySyncPort = port;
        _displaySyncBit = bit;
        _displaySyncActiveLow = activeLow;
    }

    private ushort ReadInputPins(int port)
    {
        ushort levels = Buttons[port];
        if (_motionBus?.PullDataLow == true && MotionWiring?.Pins is { } pins && port == pins.DataPort)
        {
            levels &= (ushort)~(1 << pins.DataBit);
        }
        if (port == _displaySyncPort)
        {
            bool blank = InVerticalBlank;
            ushort mask = (ushort)(1 << _displaySyncBit);
            levels = (ushort)(levels & ~mask);
            if (blank != _displaySyncActiveLow)
            {
                levels |= mask;
            }
        }
        return levels;
    }

    /// <summary>
    /// Ports A-F, eight registers each from 0x7860: data, buffer, direction,
    /// attribute and others. Data reads sample the pins; buffer reads return
    /// the programmed latch, which data and buffer writes both set.
    /// </summary>
    private void MapGpioRegisters(RegisterMap map)
    {
        for (uint port = 0; port < 6; port++)
        {
            uint data = 0x7860 + (port * 8);
            map.MapRead(data, ReadGpioData);
            // Reading the key-change latch samples the port's electrical level.
            map.MapRead(data + 6, address => ReadGpioData(address - 6));
            map.MapWrite(data, WriteGpioData);
            map.MapWrite(data + 1, data + 7, WriteGpioControl);
        }
    }

    /// <inheritdoc/>
    public ushort ReadPins(int port) => ReadGpioData((uint)(0x7860 + (port * 8)));

    private ushort ReadGpioData(uint address)
    {
        int port = (int)(address - 0x7860) / 8;
        ushort latch = _memory[address + 1];
        ushort direction = _memory[address + 2];
        return (ushort)((ReadInputPins(port) & ~direction) | (latch & direction));
    }

    private void WriteGpioData(uint address, ushort old, ushort value)
    {
        _memory[address + 1] = value;
        UpdateMotionBus(address);
        UpdateSpi0Selection();
    }

    private void WriteGpioControl(uint address, ushort old, ushort value)
    {
        UpdateMotionBus(address);
        UpdateSpi0Selection();
    }
}
