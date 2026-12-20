// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl951;

public sealed partial class HardwareTests
{
    [Fact]
    public void InputEdgesRespectPolarityAndShareIrq2()
    {
        var machine = SyntheticMachine.Create(timerInterrupt: true);
        machine.SetButton(0, true, port: 0, firstBit: 0);
        machine.SetButton(0, true, port: 5, firstBit: 15);
        machine.Bus.Write(0x7865, 4);
        machine.Bus.Write(0x788d, 0x10);
        machine.Bus.Write(0x78a6, 0x33);
        machine.SetButton(0, false, port: 0, firstBit: 0);
        Assert.True((machine.Bus.Read(0x78a0) & 3) == 1
            && (machine.Cpu.State.PendingInterrupts & (1 << 3)) != 0,
            "A0's configured rising edge sets EXTA and asserts IRQ2 without GPIO key enable.");
        machine.SetButton(0, false, port: 5, firstBit: 15);
        Assert.True((machine.Bus.Read(0x78a0) & 3) == 3,
            "F15's configured edge independently sets EXTB.");
        machine.Bus.Write(0x78a0, 1);
        Assert.True((machine.Bus.Read(0x78a0) & 3) == 2,
            "External interrupt acknowledgement preserves the other pending source.");
        machine.Bus.Write(0x78a0, 2);
        Assert.True((machine.Cpu.State.PendingInterrupts & (1 << 3)) == 0,
            "Acknowledging both external sources clears IRQ2.");
        machine.SetButton(0, true, port: 0, firstBit: 0);
        Assert.True((machine.Bus.Read(0x78a0) & 3) == 0,
            "The opposite edge does not fire until its polarity is selected.");
        machine.Bus.Write(0x78a6, 3);
        machine.SetButton(0, true, port: 5, firstBit: 15);
        Assert.True((machine.Bus.Read(0x78a0) & 3) == 2,
            "Switching polarity enables a falling edge.");
        machine.Bus.Write(0x78a0, 3);
        machine.Bus.Write(0x7862, 1);
        machine.SetButton(0, false, port: 0, firstBit: 0);
        machine.SetButton(0, true, port: 0, firstBit: 0);
        Assert.True((machine.Bus.Read(0x78a0) & 3) == 0,
            "Output pins do not generate external input interrupts.");
    }
}
