// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Compilation.IL;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Cpu;
using Xunit;

namespace GeneralPlus.Compilation.Tests;

/// <summary>
/// Check direct reads, writes and bus fallback across different memory layouts. The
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

    [Theory]
    [InlineData(0x6000, 0x6800, 0x8000, 0x9000)]
    [InlineData(0x8000, 0xa000, 0xc000, 0xe000)]
    public void ReadsAcrossMappedWindowsMatchSingleStepping(int bootStart, int bootEnd, int flashStart, int flashEnd)
    {
        var layout = new UnspMemoryLayout(0x4000, (uint)bootStart, (uint)bootEnd, (uint)flashStart,
            (uint)flashEnd, (uint)bootEnd - 1);
        // Each iteration copies boundary words into RAM. The gap and the first word
        // past flash must reach the bus, even when the surrounding block compiles.
        int[] sources = [bootStart, bootEnd - 1, flashStart, flashEnd - 1, bootEnd, flashStart - 1, flashEnd];
        var program = new List<ushort>();
        for (int i = 0; i < sources.Length; i++)
        {
            program.AddRange([0x9311, (ushort)sources[i], 0xd319, (ushort)(0x100 + i)]);
        }
        program.Add((ushort)(0xee40 + program.Count + 1));
        byte[] flash = new byte[2 * (flashEnd - flashStart)];
        flash[0] = 0x34;
        flash[1] = 0x12;
        flash[^2] = 0xcd;
        flash[^1] = 0xab;

        LayoutRun CreateRun()
        {
            var run = new LayoutRun(layout, program.ToArray(), flash);
            run.Memory[bootEnd] = 0x1111;
            run.Memory[flashStart - 1] = 0x2222;
            run.Memory[flashEnd] = 0x3333;
            return run;
        }

        var decoded = CreateRun();
        decoded.Execute();
        var compiled = CreateRun();
        compiled.Cpu.BlockCompiler = ILBlockCompiler.Create(TestThreshold);
        compiled.Execute();
        Assert.True(compiled.Cpu.CompiledBlocks > 0);

        var stepped = CreateRun();
        for (ulong i = 0; i < decoded.Cpu.InstructionCount; i++)
        {
            stepped.Cpu.Step();
        }
        ushort[] expected = [0x9311, (ushort)bootStart, 0x1234, 0xabcd, 0x1111, 0x2222, 0x3333];
        Assert.Equal(expected, stepped.Memory[0x100..(0x100 + sources.Length)]);
        Assert.True(stepped.Reads.Count > TestThreshold);
        Assert.Equal([(uint)bootEnd, (uint)flashStart - 1, (uint)flashEnd], stepped.Reads.Distinct());
        foreach (var run in new[] { decoded, compiled })
        {
            Assert.Equal(stepped.Cpu.InstructionCount, run.Cpu.InstructionCount);
            Assert.Equal(stepped.Cpu.ProgramCounter, run.Cpu.ProgramCounter);
            Assert.Equal(stepped.Memory, run.Memory);
            Assert.Equal(stepped.Cpu.State.Registers[..].ToArray(), run.Cpu.State.Registers[..].ToArray());
            Assert.Equal(stepped.Reads, run.Reads);
        }
    }

    private sealed class LayoutRun : CpuBus, ICpuHost
    {
        private int _remaining = 200;

        public LayoutRun(UnspMemoryLayout layout, ushort[]? program = null, byte[]? flash = null)
        {
            Memory[layout.ResetVector] = (ushort)layout.BootRomStart;
            (program ?? Program).CopyTo(Memory, (int)layout.BootRomStart);
            Cpu = new UnspCpu(this, layout);
            Cpu.MapDirectMemory(Memory, flash ?? []);
            Cpu.Reset();
            Cpu.EventCycleBudget = 1000;
        }

        public UnspCpu Cpu { get; }

        public ushort[] Memory { get; } = new ushort[0x10000];

        public List<uint> Reads { get; } = [];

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
            Reads.Add(address);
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
