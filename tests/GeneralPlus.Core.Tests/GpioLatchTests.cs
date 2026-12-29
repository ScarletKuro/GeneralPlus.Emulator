// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class GpioLatchTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void KeyLatchSamplesInputPinsAndOutputDrivers(int port)
    {
        var machine = SyntheticMachine.Create();
        uint data = (uint)(0x7860 + (port * 8));
        machine.Bus.Write(data + 1, 0x0080);
        machine.Bus.Write(data + 2, 0x00c0);
        machine.SetButton(0, true, port, 2);

        Assert.Equal(0xffbb, machine.Bus.Read(data + 6));
        machine.SetButton(0, false, port, 2);
        Assert.Equal(0xffbf, machine.Bus.Read(data + 6));
        Assert.Equal(0x0080, machine.Bus.Read(data + 1));
        machine.Bus.Write(data, 0x0040);
        Assert.Equal(0xff7f, machine.Bus.Read(data + 6));
    }

    // Toggle output C8, read the port through its data register or key latch,
    // and count in RAM[0x102] when C8 reads high: a fast-forwarded frame must
    // match single stepping.
    [Theory]
    [InlineData(0x7876)]
    [InlineData(0x7870)]
    public void LoopsBranchingOnAnOutputThroughEitherReadMatchStepping(int read)
    {
        ushort[] program = [0x9311, 0x7871, 0x8309, 0x0100, 0xd319, 0x7870, 0x9311, (ushort)read, 0xb309, 0x0100,
            0x5e05, 0x9711, 0x0102, 0x0641, 0xd713, 0x0102, 0x9640, 0x9240, 0x9511, 0x0100, 0x4440, 0x5e56];
        Gpl951xx batched = ProgramMachine(program);
        Gpl951xx stepped = ProgramMachine(program);

        batched.RunFrame();
        while (stepped.Cycles < Gpl951xx.FrameCycles)
        {
            stepped.StepInstruction();
        }

        Assert.Equal(stepped.Bus.Memory[0x102], batched.Bus.Memory[0x102]);
        Assert.Equal(stepped.CreateCheckpoint(), batched.CreateCheckpoint());
    }

    private static Gpl951xx ProgramMachine(ushort[] program)
    {
        byte[] boot = new byte[MemoryBus.BootRomSize];
        for (int index = 0; index < program.Length; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(index * 2), program[index]);
        }
        BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(boot.Length - 2), 0x8000);
        var machine = new Gpl951xx(boot);
        machine.Bus.Write(0x7807, 0x8009);
        machine.Cpu.State.Registers[0] = 0x1000;
        machine.Bus.Write(0x7872, 0x0100);
        return machine;
    }

    [Fact]
    public void ResumedKeyReleasePollCanFinishAndTheNextPressWakesTheCpu()
    {
        var machine = SyntheticMachine.Create();
        machine.SetButton(0, true, 1, 2);
        machine.RunFrame();
        byte[] checkpoint = machine.CreateCheckpoint();
        var resumed = SyntheticMachine.Create();
        Assert.True(resumed.TryRestoreCheckpoint(checkpoint, out string? error), error);

        // Host inputs resume released. Firmware samples this latch before sleeping.
        Assert.Equal(4, resumed.Bus.Read(0x786e) & 4);
        resumed.Bus.Write(0x786f, 4);
        resumed.Bus.Write(0x78a7, 0x0400);
        resumed.Bus.Write(0x780d, 0x500a);
        Assert.True(resumed.Sleeping);
        resumed.SetButton(0, true, 1, 2);
        Assert.False(resumed.Sleeping);
    }
}
