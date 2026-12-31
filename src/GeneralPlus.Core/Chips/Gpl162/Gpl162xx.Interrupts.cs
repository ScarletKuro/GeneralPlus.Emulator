// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Chips.Gpl162;

/// <summary>
/// The interrupt controller: three status words, each with a priority word of
/// the same layout whose set bits route that source to FIQ instead of its IRQ
/// line. Flags are held, and cleared, in the peripherals that raise them.
/// </summary>
public sealed partial class Gpl162xx
{
    private const uint InterruptStatus1 = 0x78a0;
    private const uint InterruptStatus2 = 0x78a1;
    private const uint InterruptStatus3 = 0x78a3;
    private const uint InterruptPriority1 = 0x78a4;
    private const uint InterruptPriority3 = 0x78a6;
    private const int ExternalSource = 0x0001;
    private const int DmaSource = 0x0004;
    private const int DacSourceA = 0x0010;
    private const int DacSourceB = 0x0020;
    private const int SchedulerSource = 0x0004;
    private const int TimebaseSourcesAB = 0x0300;
    private const int TimebaseSourceC = 0x0400;
    private const int TimerSources = 0xf000;
    private const int ChannelSource = 0x0001;
    private const int BeatSource = 0x0004;

    private void MapInterruptRegisters(RegisterMap map)
    {
        map.Declare(InterruptStatus1, InterruptStatus3, RegisterTiming.ReadsCurrentTime);
        map.Declare(InterruptStatus1, InterruptStatus1, RegisterTiming.ReadsCurrentTime | RegisterTiming.WriteMovesEdges);
        map.MapRead(InterruptStatus1, _ => (ushort)PendingStatus1());
        // Only the external flag clears here; the other sources clear at their own registers.
        map.MapWrite(InterruptStatus1, (_, _, value) => _externalPending &= (value & ExternalSource) == 0);
        map.MapRead(InterruptStatus2, _ => (ushort)(TimerFlags(0x8000) | (SchedulerFlag ? SchedulerSource : 0)));
        map.MapRead(InterruptStatus3, _ => (ushort)PendingStatus3());
        map.Declare(InterruptPriority1, InterruptPriority3, RegisterTiming.WriteMovesEdges);
    }

    private int PendingStatus1()
    {
        bool dma = (_dma.InterruptMask & _memory[DmaInterruptStatus]) != 0;
        return (_externalPending ? ExternalSource : 0)
            | (dma ? DmaSource : 0)
            | (_dacA.InterruptPending ? DacSourceA : 0)
            | (_dacB.InterruptPending ? DacSourceB : 0);
    }

    private int PendingStatus3()
    {
        return (_sound.ChannelInterruptPending ? ChannelSource : 0)
            | (_sound.BeatInterruptPending ? BeatSource : 0);
    }

    /// <summary>Timers A-D in bits 12-15 and timebases A-C in bits 8-10 whose control word has all of the given bits.</summary>
    private int TimerFlags(int required)
    {
        int status = 0;
        for (int timer = 0; timer < InterruptTimers; timer++)
        {
            status |= (_memory[TimerControl(timer)] & required) == required ? 0x1000 << timer : 0;
        }
        for (int timebase = 0; timebase < _timebasePhases.Length; timebase++)
        {
            status |= (_memory[TimebaseControl + timebase] & required) == required ? 0x0100 << timebase : 0;
        }
        return status;
    }

    /// <summary>Drive FIQ and the IRQ lines: 0 DACs, 3 DMA, 4 timers and sound, 5 video, 6 and 7 timebases, 6 the scheduler.</summary>
    private void UpdateInterrupts()
    {
        int status1 = PendingStatus1();
        int status2 = TimerFlags(0xc000) | (SchedulerInterruptPending ? SchedulerSource : 0);
        int status3 = PendingStatus3();
        int fast1 = status1 & _memory[InterruptPriority1];
        int fast2 = status2 & _memory[InterruptPriority1 + 1];
        int fast3 = status3 & _memory[InterruptPriority3];
        status1 ^= fast1;
        status2 ^= fast2;
        status3 ^= fast3;

        const uint lines = (1u << UnspCpu.FiqLine) | (0xffu << UnspCpu.Irq0Line);
        Cpu.SetInterruptLines(lines, ((fast1 | fast2 | fast3) != 0 ? 1u << UnspCpu.FiqLine : 0)
            | Interrupt(0, (status1 & (DacSourceA | DacSourceB)) != 0)
            | Interrupt(2, (status1 & ExternalSource) != 0)
            | Interrupt(3, (status1 & DmaSource) != 0)
            | Interrupt(4, (status2 & TimerSources) != 0 || status3 != 0)
            | Interrupt(5, (_memory[VideoInterruptEnable] & _memory[VideoInterruptStatus]) != 0)
            | Interrupt(6, (status2 & (TimebaseSourceC | SchedulerSource)) != 0)
            | Interrupt(7, (status2 & TimebaseSourcesAB) != 0));
    }

    private static uint Interrupt(int line, bool asserted)
    {
        return asserted ? 1u << (UnspCpu.Irq0Line + line) : 0;
    }
}
