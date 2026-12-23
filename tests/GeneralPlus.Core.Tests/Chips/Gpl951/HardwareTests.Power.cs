// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl951;

public sealed partial class HardwareTests
{
    [Fact]
    public void PowerControlAndTimerCountersFollowClockState()
    {
        var machine = SyntheticMachine.Create(timerInterrupt: true);
        Assert.True(machine.Bus.Read(0x7802) == 0, "The dedicated power key starts released.");
        machine.Bus.Write(0x7809, 0x4000);
        machine.Bus.Write(0x100, 0x1234);
        machine.SetPowerKey(true);
        Assert.True(machine.Bus.Read(0x7802) == 1 && machine.Bus.Read(0x100) == 0x1234,
            "Pressing the power key while powered supplies its input without resetting RAM.");
        machine.SetPowerKey(false);
        machine.Bus.Write(0x7809, 0);
        Assert.True(machine.Sleeping, "Releasing the power-control strobe suspends the CPU.");
        machine.Rtc.Registers[0x90] = 0x69;
        machine.Advance(100);
        machine.SetButton(0, down: true, port: 5, firstBit: 15);
        machine.SetPowerKey(true);
        Assert.True((machine.Bus.Read(0x7888) & 0x8000) == 0,
            "A button held while the power key restarts the chip stays held: the board drives the pin.");
        machine.SetButton(0, down: false, port: 5, firstBit: 15);
        Assert.True(machine.Cycles == 0 && machine.Bus.Read(0x100) == 0
            && machine.Rtc.Registers[0x90] == 0x69 && machine.PowerKeyPressed,
            "A power-key edge with power output off restarts the CPU and retains RTC state.");
        machine.SetPowerKey(false);
        Assert.True(machine.Bus.Read(0x7802) == 0, "Releasing the power key updates its hardware input.");
        machine.Bus.Write(0x7807, 0x8009);

        int[] controls = [0x7a00, 0x7a08, 0x7a10, 0x7a18, 0x7a20, 0x7a21, 0x78e0, 0x78e8];
        int[] preloads = [0x7a02, 0x7a0a, 0x7a12, 0x7a1a, 0x7a24, 0x7a25, 0x78e2, 0x78ea];
        int[] counters = [0x7a04, 0x7a0c, 0x7a14, 0x7a1c, 0x7a2a, 0x7a2b, 0x78e4, 0x78ec];
        for (int timer = 0; timer < controls.Length; timer++)
        {
            machine.Bus.Write((uint)preloads[timer], 0xfffc);
            machine.Bus.Write((uint)controls[timer], 0x2060);
            machine.Advance(2);
            // Source 0 is SYSCLK / 2, except for Timer F, which counts SYSCLK.
            ushort counted = timer == 5 ? (ushort)0xfffe : (ushort)0xfffd;
            Assert.True(machine.Bus.Read((uint)counters[timer]) == counted,
                "Timer up-count reads advance from the preload at the selected clock rate.");
            machine.Advance(6);
            Assert.True(machine.Bus.Read((uint)counters[timer]) == 0xfffc,
                "Timer up-count reads reload on overflow.");
            machine.Bus.Write((uint)controls[timer], 0);
            machine.Advance(2);
            Assert.True(machine.Bus.Read((uint)counters[timer]) == 0xfffc,
                "Stopped timer up-count reads retain their current count.");
        }
    }
}
