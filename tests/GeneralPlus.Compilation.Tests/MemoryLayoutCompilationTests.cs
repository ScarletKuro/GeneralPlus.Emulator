// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Compilation.IL;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Cpu;
using Xunit;

namespace GeneralPlus.Compilation.Tests;

/// <summary>
/// Generated code takes RAM's end from the chip's memory layout: with a
/// smaller RAM than the GPL951xx's, a store above it must reach the bus from
/// compiled code and decoded blocks as it does from the interpreter. The
/// shared translator is run through the IL backend; WebAssembly runs only
/// under Node.js.
/// </summary>
public sealed class MemoryLayoutCompilationTests
{
    private const int TestThreshold = 64;

    // r1 = 1; loop: [0x3000] = r1; [0x1000] = r1; r1 += 1; jmp loop
    private static readonly ushort[] Program = [0x9241, 0xd319, 0x3000, 0xd319, 0x1000, 0x0241, 0xee46];

    [Theory]
    [InlineData(0x7000u, false, true)]
    [InlineData(0x2800u, true, true)]
    [InlineData(0x7000u, false, false)]
    [InlineData(0x2800u, true, false)]
    public void StoresBypassTheBusOnlyBelowTheLayoutsRamEnd(uint ramEnd, bool throughBus, bool compiled)
    {
        var run = new LayoutRun(Gpl951xx.MemoryLayout with { RamEnd = ramEnd });
        if (compiled)
        {
            ILBlockCompiler? compiler = ILBlockCompiler.Create(TestThreshold);
            Assert.NotNull(compiler);
            run.Cpu.BlockCompiler = compiler;
        }

        run.Execute();

        int iterations = run.Memory[0x3000];
        Assert.True(iterations > 10 * TestThreshold, $"{iterations} iterations");
        Assert.Equal(compiled, run.Cpu.CompiledBlocks > 0);
        Assert.Equal(run.Memory[0x3000], run.Memory[0x1000]);
        Assert.Equal(throughBus ? iterations : 0, run.Writes.Count(address => address == 0x3000));
        Assert.DoesNotContain(0x1000u, run.Writes);
    }

    private sealed class LayoutRun : CpuBus, ICpuHost
    {
        private int _remaining = 200;

        public LayoutRun(UnspMemoryLayout layout)
        {
            Memory[layout.ResetVector] = (ushort)layout.BootRomStart;
            Program.CopyTo(Memory, (int)layout.BootRomStart);
            Cpu = new UnspCpu(this, layout);
            Cpu.MapDirectMemory(Memory, []);
            Cpu.Reset();
            Cpu.EventCycleBudget = 1000;
        }

        public UnspCpu Cpu { get; }

        public ushort[] Memory { get; } = new ushort[0x10000];

        public List<uint> Writes { get; } = [];

        public void Execute()
        {
            Cpu.BeginExecution();
            while (!Cpu.StopRequested)
            {
                Cpu.Run(this, observeLoops: false);
            }
            Cpu.EndExecution();
        }

        public override ushort Read(uint address)
        {
            return Memory[address];
        }

        public override void Write(uint address, ushort value)
        {
            Writes.Add(address);
            Memory[address] = value;
        }

        void ICpuHost.OnCycleBudgetReached()
        {
            Cpu.PendingCycles = 0;
            Cpu.EventCycleBudget = 1000;
            if (--_remaining == 0)
            {
                Cpu.StopRequested = true;
            }
        }

        void ICpuHost.OnClockChanged()
        {
        }

        void ICpuHost.OnInterruptEntered(int entryCycles)
        {
        }

        void ICpuHost.ObserveLoopInstruction(int cycles, int entryCycles, ulong romInstruction)
        {
        }

        void ICpuHost.OnEmptyBootRegion(uint address)
        {
        }
    }
}
