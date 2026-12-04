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
        var cpu = new UnspCpu(new ArrayBus(memory));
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

    /// <summary>
    /// A bus write that changes code, as a flash erase or program through the
    /// SPI controller does, invalidates decoded blocks. The block running that
    /// write must not go on to execute instructions decoded before the change.
    /// </summary>
    [Fact]
    public void ARunningBlockStopsWhenItsCodeChanges()
    {
        var memory = new ushort[0x400000];
        var bus = new CodePatchingBus(memory);
        var cpu = new UnspCpu(bus);
        bus.Cpu = cpu;
        cpu.MapDirectMemory(memory, []);
        memory[0x8fff] = 0x8000;
        memory[0x8000] = 0x9319; // [0x7100] = r1: the write that changes code
        memory[0x8001] = CodePatchingBus.PatchRegister;
        memory[0x8002] = 0x0441; // r2 += 1, which the write replaces with r2 += 2
        for (uint address = 0x8003; address < 0x8040; address++)
        {
            memory[address] = 0x0641; // r3 += 1
        }
        cpu.Reset();
        cpu.State.Registers[2] = 0;
        cpu.EventCycleBudget = 200;
        var host = new BudgetHost(cpu);

        cpu.BeginExecution();
        cpu.Run(host, observeLoops: false);
        cpu.EndExecution();

        Assert.True(bus.Patched, "The test code must reach the write that changes it.");
        Assert.Equal(2u, cpu.State.Registers[2]);
    }

    /// <summary>A word-array bus where a write to one I/O register rewrites code and invalidates decoded blocks.</summary>
    private sealed class CodePatchingBus(ushort[] memory) : ICpuBus
    {
        public const ushort PatchRegister = 0x7100;

        public UnspCpu? Cpu { get; set; }

        public bool Patched { get; private set; }

        public ushort Read(uint address)
        {
            return memory[address];
        }

        public void Write(uint address, ushort value)
        {
            if (address == PatchRegister)
            {
                memory[0x8002] = 0x0442; // r2 += 2
                Assert.NotNull(Cpu);
                Cpu.InvalidateDecodedBlocks();
                Patched = true;
                return;
            }
            memory[address] = value;
        }
    }

    /// <summary>Stops the run at the first cycle-budget edge.</summary>
    private sealed class BudgetHost(UnspCpu cpu) : ICpuHost
    {
        public void OnCycleBudgetReached()
        {
            cpu.StopRequested = true;
        }

        public void OnEmptyBootRegion(uint address)
        {
        }

        public void OnClockChanged()
        {
        }

        public void OnInterruptEntered(int entryCycles)
        {
        }

        public void ObserveLoopInstruction(int cycles, int entryCycles, ulong romInstruction)
        {
        }
    }

    /// <summary>
    /// Blocks run during independent boot, but none starts in the empty boot
    /// region: its zero words decode as ALU instructions a block could hold,
    /// and execution there must reach the trap instead.
    /// </summary>
    [Fact]
    public void AnEmptyBootRegionTrapsWithBlocksEnabled()
    {
        var memory = new ushort[0x400000];
        var cpu = new UnspCpu(new ArrayBus(memory));
        cpu.MapDirectMemory(memory, []);
        memory[0x8fff] = 0x8000;
        cpu.Reset();
        cpu.TrapEmptyBootRegion = true;
        var host = new TrapHost(cpu);

        cpu.BeginExecution();
        cpu.Run(host, observeLoops: false);
        cpu.EndExecution();

        Assert.Equal(0x8000u, host.TrapAddress);
    }

    private sealed class TrapHost(UnspCpu cpu) : ICpuHost
    {
        public uint? TrapAddress { get; private set; }

        public void OnEmptyBootRegion(uint address)
        {
            TrapAddress = address;
            cpu.StopRequested = true;
        }

        public void OnCycleBudgetReached()
        {
        }

        public void OnClockChanged()
        {
        }

        public void OnInterruptEntered(int entryCycles)
        {
        }

        public void ObserveLoopInstruction(int cycles, int entryCycles, ulong romInstruction)
        {
        }
    }
}
