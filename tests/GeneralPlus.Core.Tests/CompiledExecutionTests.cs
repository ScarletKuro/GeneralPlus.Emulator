// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.Chips.Gpl951;
using Xunit;

namespace GeneralPlus.Core.Tests;

/// <summary>
/// The C# side of compiled execution, without generated code: a compiler
/// whose functions exit at once makes C# run every instruction through the
/// compiled path's exit handling. Generated code itself is verified under
/// Node.js (tool/GeneralPlus.RuntimeBench.Wasm --verify).
/// </summary>
public sealed class CompiledExecutionTests
{
    // A loop over the block forms and register accesses compiled code handles:
    // indirect post-increment, RAM stores, a stable read, a plain store, a
    // queued write, ALU and backward jumps.
    private static readonly ushort[] Program =
    [
        0x9709, 0x0040, // r3 = 0x40
        0x9509, 0x0200, // r2 = 0x200
        0x9909, 0x0300, // r4 = 0x300
        0x9ad2,         // loop: bp = [r2++]
        0xd2d4,         // [r4++] = r1
        0x9311, 0x705a, // r1 = [705a]
        0xdb1d, 0x705b, // [705b] = bp
        0xd91c, 0x7050, // [7050] = r4
        0x0441,         // r2 += 1
        0x2641,         // r3 -= 1
        0x4e4b,         // jne loop
        0xee52,         // jmp to the start
    ];

    [Fact]
    public void ExitingCompiledCodeRunsAsTheBlockExecutor()
    {
        Gpl951xx compiled = CreateMachine();
        Gpl951xx interpreted = CreateMachine();
        var compiler = new ExitingCompiler();
        compiled.Cpu.BlockCompiler = compiler;

        for (int frame = 0; frame < 30; frame++)
        {
            compiled.RunFrame();
            interpreted.RunFrame();
            Assert.Equal(interpreted.Cycles, compiled.Cycles);
            Assert.Equal(interpreted.Instructions, compiled.Instructions);
            Assert.Equal(interpreted.CreateCheckpoint(), compiled.CreateCheckpoint());
        }
        Assert.True(compiled.Cpu.CompiledBlocks > 0);
        Assert.True(compiler.Runs > 0);
    }

    [Fact]
    public void BlocksThatOnlyExitAreReviewedAgainAfterResting()
    {
        Gpl951xx machine = CreateMachine();
        machine.Cpu.BlockCompiler = new ExitingCompiler();

        for (int frame = 0; frame < 120; frame++)
        {
            machine.RunFrame();
        }

        // Every run exits, so each review fails; a block that fails twice was
        // compiled again after its first rest instead of being given up.
        Assert.True(machine.Cpu.InterpretedAgainBlocks > machine.Cpu.CompiledBlocks,
            $"{machine.Cpu.InterpretedAgainBlocks} failed reviews for {machine.Cpu.CompiledBlocks} compiled blocks");
        Assert.Equal(0, machine.Cpu.UncompilableBlocks);
    }

    [Fact]
    public void FunctionsAreReleasedWhenBlocksAreDiscarded()
    {
        Gpl951xx machine = CreateMachine();
        var compiler = new ExitingCompiler();
        machine.Cpu.BlockCompiler = compiler;
        machine.RunFrame();
        machine.RunFrame();
        Assert.True(compiler.Live.Count > 0);

        machine.Cpu.BlockCompiler = null;

        Assert.Empty(compiler.Live);
        Assert.Equal(compiler.Installed, compiler.Released);
    }

    [Fact]
    public void BlocksCompiledBesideTheEmulationAreInterpretedUntilTheyAreReady()
    {
        Gpl951xx compiled = CreateMachine();
        Gpl951xx interpreted = CreateMachine();
        var compiler = new ExitingCompiler { Beside = true };
        compiled.Cpu.BlockCompiler = compiler;

        for (int frame = 0; frame < 20; frame++)
        {
            if (frame == 10)
            {
                Assert.NotEmpty(compiler.Started);
                Assert.Equal(0, compiled.Cpu.CompiledBlocks);
                Assert.Equal(0, compiler.Runs);
                compiler.Started.ForEach(compilation => compilation.Complete());
            }
            compiled.RunFrame();
            interpreted.RunFrame();
            Assert.Equal(interpreted.CreateCheckpoint(), compiled.CreateCheckpoint());
        }

        Assert.True(compiled.Cpu.CompiledBlocks > 0);
        Assert.True(compiler.Runs > 0);
    }

    [Fact]
    public void ABlockWhoseCompilationFailsStaysInterpreted()
    {
        Gpl951xx machine = CreateMachine();
        var compiler = new ExitingCompiler { Beside = true };
        machine.Cpu.BlockCompiler = compiler;
        machine.RunFrame();
        machine.RunFrame();
        int started = compiler.Started.Count;
        Assert.True(started > 0);

        compiler.Started.ForEach(compilation => compilation.Complete(failed: true));
        machine.RunFrame();
        machine.RunFrame();

        Assert.True(machine.Cpu.UncompilableBlocks > 0);
        Assert.Equal(0, machine.Cpu.CompiledBlocks);
        Assert.Equal(started, compiler.Started.Count);
    }

    [Fact]
    public void CompilationsOfDiscardedBlocksAreNeverInstalled()
    {
        Gpl951xx machine = CreateMachine();
        var compiler = new ExitingCompiler { Beside = true };
        machine.Cpu.BlockCompiler = compiler;
        machine.RunFrame();
        machine.RunFrame();
        Assert.NotEmpty(compiler.Started);
        Assert.DoesNotContain(compiler.Started, compilation => compilation.Abandoned);

        machine.Cpu.BlockCompiler = null;
        Assert.All(compiler.Started, compilation => Assert.True(compilation.Abandoned));
        compiler.Started.ForEach(compilation => compilation.Complete());
        machine.RunFrame();

        Assert.Equal(0, compiler.Installed);
    }

    /// <summary>Three loops whose blocks share one two-way set of the block cache, so each visit evicts one.</summary>
    [Fact]
    public void CompilationsOfEvictedBlocksAreAbandoned()
    {
        const int Spacing = 0x10000;
        var boot = new byte[MemoryBus.BootRomSize];
        BinaryPrimitives.WriteUInt16LittleEndian(boot, 0xfe83); // goto 0x30000
        BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(boot.Length - 2), 0x8000);
        var flash = new byte[0x100000];
        for (int loop = 0; loop < 3; loop++)
        {
            // r3 = 0x100; r4 = 0x300; loop: [r4++] = r1; r3 -= 1; jne loop; goto the next loop
            ushort[] code = [0x9709, 0x0100, 0x9909, 0x0300, 0xd2d4, 0x2641, 0x4e43, (ushort)(0xfe83 + ((loop + 1) % 3)), 0x0000];
            for (int index = 0; index < code.Length; index++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(flash.AsSpan((int)(0x30000 - Gpl951xx.MemoryLayout.FlashStart + (loop * Spacing) + index) * 2), code[index]);
            }
        }
        var machine = new Gpl951xx(boot, flash);
        machine.Bus.Write(0x7807, 0x8009); // 96 MHz PLL / 2 = 48 MHz.
        var compiler = new ExitingCompiler { Beside = true };
        machine.Cpu.BlockCompiler = compiler;

        machine.RunFrame();
        machine.RunFrame();

        Assert.Contains(compiler.Started, compilation => compilation.Abandoned);
        int waiting = compiler.Started.Count(compilation => !compilation.Abandoned);
        Assert.True(waiting < compiler.Started.Count / 2, $"{waiting} of {compiler.Started.Count} compilations still wait");
    }

    private static Gpl951xx CreateMachine()
    {
        var boot = new byte[MemoryBus.BootRomSize];
        for (int index = 0; index < Program.Length; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(index * 2), Program[index]);
        }
        BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(boot.Length - 2), 0x8000);
        var machine = new Gpl951xx(boot);
        machine.Bus.Write(0x7807, 0x8009); // 96 MHz PLL / 2 = 48 MHz.
        return machine;
    }

    /// <summary>A compiler whose every function exits at its first instruction, so C# runs it.</summary>
    private sealed unsafe class ExitingCompiler : BlockCompiler
    {
        private int _next;

        /// <summary>Whether blocks compile beside the emulation, each until the test completes it.</summary>
        public bool Beside { get; init; }

        public List<PendingCompilation> Started { get; } = [];

        public HashSet<int> Live { get; } = [];

        public int Installed { get; private set; }

        public int Released { get; private set; }

        public long Runs { get; private set; }

        public override bool CanCompile(ReadOnlySpan<BlockInstruction> instructions)
        {
            return true;
        }

        public override int Compile(BlockInstruction[] instructions, uint[] addresses, CpuBus bus, UnspMemoryLayout layout,
            out uint[] cachedRegisters)
        {
            Assert.Equal(instructions.Length + 1, addresses.Length);
            cachedRegisters = [];
            Installed++;
            Live.Add(_next);
            return _next++;
        }

        public override BlockCompilation? Begin(BlockInstruction[] instructions, uint[] addresses, CpuBus bus, UnspMemoryLayout layout)
        {
            if (!Beside)
            {
                return null;
            }
            var compilation = new PendingCompilation(() => Compile(instructions, addresses, bus, layout, out _));
            Started.Add(compilation);
            return compilation;
        }

        public override void Release(int function)
        {
            Assert.True(Live.Remove(function), $"function {function} released twice or never installed");
            Released++;
        }

        public override int Run(int function, nint context)
        {
            Assert.Contains(function, Live);
            Runs++;
            byte* block = (byte*)context;
            *(int*)(block + CompiledContext.ExitIndex) = *(int*)(block + CompiledContext.Start);
            *(int*)(block + CompiledContext.Looped) = 0;
            return (int)CompiledExit.Interpret;
        }
    }

    /// <summary>A compilation that ends when the test says so.</summary>
    private sealed class PendingCompilation(Func<int> install) : BlockCompilation
    {
        private bool _completed;
        private bool _failed;

        public override bool IsCompleted => _completed;

        public bool Abandoned { get; private set; }

        public override void Abandon()
        {
            Assert.False(Abandoned);
            Abandoned = true;
        }

        public void Complete(bool failed = false)
        {
            _failed = failed;
            _completed = true;
        }

        public override int Install(out uint[] cachedRegisters)
        {
            Assert.True(_completed);
            cachedRegisters = [];
            return _failed ? throw new InvalidOperationException("The compilation failed.") : install();
        }
    }
}
