// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Hardware;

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
        if (_motionBus?.PullDataLow == true && port == _motionDataPort)
        {
            levels &= (ushort)~(1 << _motionDataBit);
        }
        if (port == _displaySyncPort)
        {
            bool blank = Cycles % FrameCycles > FrameCycles * 9 / 10;
            ushort mask = (ushort)(1 << _displaySyncBit);
            levels = (ushort)(levels & ~mask);
            if (blank != _displaySyncActiveLow)
            {
                levels |= mask;
            }
        }
        return levels;
    }
}
