// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;

namespace GeneralPlus.Core.Chips.Gpl162;

public sealed partial class Gpl16238B
{
    private const int ClockHz = 48_000_000;
    private int _frameCycles;
    private long _timerBPhase;

    /// <summary>Number of frame boundaries at the provisional 48 MHz / 60 Hz timing.</summary>
    public long Frames { get; private set; }

    /// <summary>Executes one instruction and advances timer B and the video interrupt clock.</summary>
    public int Step()
    {
        int cycles = Cpu.Step();
        // Timer B, free-running crystal source. Other sources need clock-tree support.
        if ((_memory[0x78c8] & 0x200f) == 0x2002)
        {
            _timerBPhase += cycles * 32768L;
            long period = (65536L - _memory[0x78ca]) * ClockHz;
            if (_timerBPhase >= period)
            {
                _timerBPhase %= period;
                _memory[0x78c8] |= 0x8000;
                UpdateTimerInterrupt();
            }
        }
        _frameCycles += cycles;
        const int framePeriod = ClockHz / 60;
        if (_frameCycles >= framePeriod)
        {
            _frameCycles -= framePeriod;
            Frames++;
            _memory[0x7063] |= 1;
            UpdateVideoInterrupt();
        }
        return cycles;
    }

    private void UpdateTimerInterrupt()
    {
        bool pending = (_memory[0x78c8] & 0xc000) == 0xc000;
        _memory[0x78a1] = (ushort)((_memory[0x78a1] & ~0x2000) | (pending ? 0x2000 : 0));
        Cpu.SetInterruptLine(UnspCpu.Irq0Line + 4, pending);
    }

    private void UpdateVideoInterrupt()
    {
        Cpu.SetInterruptLine(UnspCpu.Irq0Line + 5, (_memory[0x7062] & _memory[0x7063] & 1) != 0);
    }
}
