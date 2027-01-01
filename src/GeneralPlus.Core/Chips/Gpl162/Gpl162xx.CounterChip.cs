// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.External;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl162;

// A chip on the board that keeps the position in a list of games.
public sealed partial class Gpl162xx
{
    private CounterChip? _counter;
    private PortPin _counterData;
    private PortPin _counterClock;
    private PortPin _counterReady;

    /// <summary>Wires the chip that counts for the firmware.</summary>
    /// <param name="data">The data pin, which both sides drive.</param>
    /// <param name="clock">The clock pin.</param>
    /// <param name="ready">The pin the chip answers each level of the clock on.</param>
    public void ConnectCounterChip(PortPin data, PortPin clock, PortPin ready)
    {
        CheckPin(data, nameof(data));
        CheckPin(clock, nameof(clock));
        CheckPin(ready, nameof(ready));
        _counter = new CounterChip();
        _counterData = data;
        _counterClock = clock;
        _counterReady = ready;
        UpdateCounterChip();
    }

    private void UpdateCounterChip()
    {
        bool selected = (_memory[PortData(_counterReady.Port) + 2] & (1 << _counterReady.Bit)) == 0;
        _counter?.Update(selected, IsDrivenHigh(_counterClock), IsDrivenHigh(_counterData));
    }

    /// <summary>The levels of a port with those the chip gives the pins that the CPU reads.</summary>
    private int WithCounterLevels(CounterChip counter, int port, int levels)
    {
        int inputs = ~_memory[PortData(port) + 2];
        if (port == _counterReady.Port)
        {
            levels = WithLevel(levels, inputs & (1 << _counterReady.Bit), counter.Ready);
        }
        if (port == _counterData.Port && counter.Drives)
        {
            levels = WithLevel(levels, inputs & (1 << _counterData.Bit), counter.Output);
        }
        return levels;
    }

    /// <summary>Only boards with the chip record it; the board identity tells them apart.</summary>
    private void ArchiveCounterChip(SessionArchive archive) => _counter?.Archive(archive);
}
