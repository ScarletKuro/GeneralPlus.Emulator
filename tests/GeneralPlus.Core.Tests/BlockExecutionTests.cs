// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Hardware;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class BlockExecutionTests
{
    /// <summary>
    /// Blocks resolve dependency stalls from the data accesses an opcode always
    /// makes. Executing each such opcode instruction by instruction must make
    /// exactly those accesses.
    /// </summary>
    [Fact]
    public void BlockOpcodesMakeTheDataAccessesTheirTimingAssumes()
    {
        var memory = new ushort[0x400000];
        var cpu = new UnspCpu(address => memory[address], (address, value) => memory[address] = value);
        int checkedOpcodes = 0;
        for (int opcode = 0; opcode < 0x10000; opcode++)
        {
            if (!UnspCpu.TryGetBlockAccess((ushort)opcode, out uint expected))
            {
                continue;
            }
            memory[0x8fff] = 0x8000;
            memory[0x8000] = (ushort)opcode;
            memory[0x8001] = 0x0200;
            cpu.Reset();
            for (int register = 0; register < 6; register++)
            {
                cpu.State.Registers[register] = 0x0100 + (uint)register;
            }

            cpu.Step();

            Assert.True(expected == cpu.LastDataAccess, $"Opcode {opcode:x4}: expected {expected:x}, made {cpu.LastDataAccess:x}.");
            checkedOpcodes++;
        }
        Assert.True(checkedOpcodes > 20000, $"Only {checkedOpcodes} block opcodes were checked.");
    }

    [Fact]
    public void FlashChangesNotifyTheDecodedCode()
    {
        var image = new byte[0x100000];
        Array.Fill(image, (byte)255);
        var flash = new SpiFlash(image);
        int notifications = 0;
        flash.ContentsChanged = () => notifications++;

        flash.Begin(6);
        flash.Begin(2);
        flash.Transfer(0);
        flash.Transfer(0x01);
        flash.Transfer(0x23);
        flash.Transfer(0x42);
        Assert.Equal(1, notifications);

        flash.Begin(6);
        flash.Begin(0x20);
        flash.Transfer(0);
        flash.Transfer(0x01);
        flash.Transfer(0x23);
        Assert.Equal(2, notifications);

        flash.LoadPersistentImage(image);
        Assert.Equal(3, notifications);
    }

    [Fact]
    public void TheMachineInvalidatesDecodedBlocksOnFlashChanges()
    {
        var machine = new Gpl951xx(new byte[MemoryBus.BootRomSize]);

        Assert.NotNull(machine.Bus.Flash.ContentsChanged);
    }
}
