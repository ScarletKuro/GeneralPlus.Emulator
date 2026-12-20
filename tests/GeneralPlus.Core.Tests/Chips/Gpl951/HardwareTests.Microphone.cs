// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl951;

public sealed partial class HardwareTests
{
    [Fact]
    public void TimerFClocksMicrophoneConversions()
    {
        var machine = SyntheticMachine.Create(timerInterrupt: true);
        machine.Bus.Write(0x7a23, 0xfffe);
        // Eight counts of SYSCLK, which Timer F counts directly: eight master ticks.
        machine.Bus.Write(0x7a25, 0xfff8);
        machine.Bus.Write(0x7a21, 0x2060);
        // Signed data (C_MICADC_SignData): reads return the host sample as is.
        machine.Bus.Write(0x79b0, 0x10a0);
        machine.Bus.Write(0x79b3, 0xc880);
        machine.Advance(31);
        Assert.True((machine.Bus.Read(0x78a1) & 1) == 0,
            "MICADC waits for the configured conversion threshold using Timer F preload at 7a25.");
        machine.MicrophoneSample = 30000;
        machine.Advance(1);
        Assert.True((machine.Bus.Read(0x78a1) & 1) != 0
            && (machine.Cpu.State.PendingInterrupts & (1 << 2)) != 0,
            "MICADC conversion ready appears in MINT status and asserts IRQ1.");
        byte[] checkpoint = machine.CreateCheckpoint();
        Assert.True(machine.Bus.Read(0x79b4) == 30000
            && (machine.Bus.Read(0x78a1) & 1) == 0,
            "Reading below the DMA threshold clears the microphone IRQ and returns the host signal.");
        Assert.True(machine.TryRestoreCheckpoint(checkpoint, out _)
            && (machine.Bus.Read(0x79b3) & 0x801f) == 0x8004,
            "The native checkpoint layout retains microphone conversion count and pending state.");
        machine.Bus.Write(0x79b3, 0xc080);
        Assert.True((machine.Bus.Read(0x78a1) & 1) == 0
            && (machine.Cpu.State.PendingInterrupts & (1 << 2)) == 0,
            "Writing one acknowledges the microphone IRQ without losing its conversion count.");
        machine.Advance(8);
        Assert.True((machine.Bus.Read(0x78a1) & 1) != 0,
            "Further conversions can assert another microphone interrupt.");
        machine.Bus.Write(0x79b3, 0xc080);
        machine.Bus.Write(0x79b0, 0x80);
        machine.Advance(32);
        Assert.True((machine.Bus.Read(0x78a1) & 1) == 0,
            "Disabling the microphone prevents new conversions.");
    }
}
