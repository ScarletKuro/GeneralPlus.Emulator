// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl162;

// An oscillator on the board that firmware looks for to recognise its own hardware: it
// stops it, expects a steady low level, starts it and times the changes that follow.
public sealed partial class Gpl162xx
{
    private const long BlinkerStopped = -1;
    private PortPin _blinkerOutput;
    private PortPin[] _blinkerStops = [];
    private long _blinkerHalfPeriod;
    private long _blinkerStart = BlinkerStopped;

    /// <summary>
    /// Wires an oscillator whose output toggles while the chip drives every stop pin low
    /// and is low otherwise.
    /// </summary>
    /// <param name="output">The input pin that reads it. Not IOB8, whose changes can interrupt.</param>
    /// <param name="halfPeriodMilliseconds">Time between changes of the output.</param>
    /// <param name="stops">The pins that stop it.</param>
    public void ConnectBlinker(PortPin output, int halfPeriodMilliseconds, params ReadOnlySpan<PortPin> stops)
    {
        CheckPin(output, nameof(output));
        if (PortData(output.Port) == ExternalInterruptPort && 1 << output.Bit == ExternalInterruptPin)
        {
            throw new ArgumentException("The oscillator cannot use the external interrupt pin.", nameof(output));
        }
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(halfPeriodMilliseconds);
        ArgumentOutOfRangeException.ThrowIfZero(stops.Length, nameof(stops));
        foreach (PortPin stop in stops)
        {
            CheckPin(stop, nameof(stops));
        }
        _blinkerOutput = output;
        _blinkerStops = stops.ToArray();
        _blinkerHalfPeriod = halfPeriodMilliseconds * (ClockHz / 1000L);
        UpdateBlinker();
    }

    /// <summary>Starts or stops the oscillator after a change of the pins; starting begins a low half-period.</summary>
    private void UpdateBlinker()
    {
        if (_blinkerStops.Length == 0)
        {
            return;
        }
        bool running = true;
        foreach (PortPin stop in _blinkerStops)
        {
            running &= ((DrivenLow(stop.Port) >> stop.Bit) & 1) != 0;
        }
        if (!running)
        {
            _blinkerStart = BlinkerStopped;
        }
        else if (_blinkerStart == BlinkerStopped)
        {
            _blinkerStart = Cpu.PendingCycles;
        }
    }

    private bool BlinkerHigh()
        => _blinkerStart != BlinkerStopped && (((Cpu.PendingCycles - _blinkerStart) / _blinkerHalfPeriod) & 1) != 0;

    /// <summary>Only boards with an oscillator record it; the board identity tells them apart.</summary>
    private void ArchiveBlinker(SessionArchive archive)
    {
        if (_blinkerStops.Length != 0)
        {
            _blinkerStart = archive.I64(_blinkerStart);
        }
    }

    private bool ValidBlinker() => _blinkerStart >= BlinkerStopped && _blinkerStart <= Cpu.PendingCycles;
}
