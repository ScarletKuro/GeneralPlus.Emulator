// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Hardware;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class SchedulerTests
{
    [Fact]
    public void BatchedFramesMatchSingleInstructionSteppingWhilePollingTimers()
    {
        Gpl951xx batched = CreatePollingMachine();
        Gpl951xx stepped = CreatePollingMachine();

        for (int frame = 1; frame <= 3; frame++)
        {
            batched.RunFrame();
            while (stepped.Cycles < Gpl951xx.FrameCycles * (ulong)frame)
            {
                stepped.StepInstruction();
            }

            Assert.Equal(stepped.Cycles, batched.Cycles);
            Assert.Equal(stepped.Instructions, batched.Instructions);
            Assert.Equal(stepped.Bus.Memory, batched.Bus.Memory);
        }
        Assert.NotEqual(0, batched.Bus.Memory[0x0100]);
    }

    [Fact]
    public void BatchedFramesMatchSingleInstructionSteppingWithTimerInterrupts()
    {
        Gpl951xx batched = CreatePollingMachine(interrupts: true);
        Gpl951xx stepped = CreatePollingMachine(interrupts: true);

        for (int frame = 1; frame <= 3; frame++)
        {
            batched.RunFrame();
            while (stepped.Cycles < Gpl951xx.FrameCycles * (ulong)frame)
            {
                stepped.StepInstruction();
            }

            Assert.Equal(stepped.Cycles, batched.Cycles);
            Assert.Equal(stepped.Instructions, batched.Instructions);
            Assert.Equal(stepped.Bus.Memory, batched.Bus.Memory);
        }
        Assert.Equal(0xe060, batched.Bus.Memory[0x0101]);
        Assert.Equal(0x6060, batched.Bus.Memory[0x7a00] & 0x7fff);
    }

    [Fact]
    public void IdleEdgeSourcesDoNotShortenTheSchedulingHorizon()
    {
        // No timers or timebases are enabled; the audio sample clock is the
        // nearest edge.
        var machine = SyntheticMachine.Create();
        machine.Advance(10);

        Assert.Equal(990ul, machine.TicksUntilNextEvent());
    }

    [Fact]
    public void HostClockWriteAppliesBeforeTheNextInstruction()
    {
        var machine = SyntheticMachine.Create();

        machine.StepInstruction();

        // SyntheticMachine selects 48 MHz from the host; one jump costs four
        // cycles, which is exactly four 48 MHz master ticks.
        Assert.Equal(4ul, machine.Cycles);
    }

    private static Gpl951xx CreatePollingMachine(bool interrupts = false)
    {
        // loop: r1 = [0x7a04]; [0x0100] = r1; jmp loop
        ushort[] program = [0x9311, 0x7a04, 0xd311, 0x0100, 0xee45];
        var boot = new byte[MemoryBus.BootRomSize];
        for (int index = 0; index < program.Length; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(index * 2), program[index]);
        }
        BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(boot.Length - 2), 0x8000);
        var machine = new Gpl951xx(boot);
        machine.Bus.Write(0x7807, 0x8009);
        // Timer A counts SYSCLK/2 with a short period, so its counter changes
        // between polls and its overflows are frequent scheduler events.
        machine.Bus.Write(0x7a02, 0xff00);
        if (!interrupts)
        {
            machine.Bus.Write(0x7a00, 0x2060);
            return machine;
        }

        // handler: r1 = 0xe060; [0x7a00] = r1 (acknowledge); [0x0101] = r1; reti
        ushort[] handler = [0x9309, 0xe060, 0xd311, 0x7a00, 0xd311, 0x0101, 0x9a98];
        for (int index = 0; index < handler.Length; index++)
        {
            machine.Bus.Write((uint)(0x200 + index), handler[index]);
        }
        machine.Cpu.VectorBase = 0x100;
        machine.Bus.Write(0x10c, 0x200);
        machine.Cpu.State.EnableIrq = 1;
        machine.Cpu.State.Registers[0] = 0x1000;
        machine.Bus.Write(0x7a00, 0x6060);
        return machine;
    }
}
