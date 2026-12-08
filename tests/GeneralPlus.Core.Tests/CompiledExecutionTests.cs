// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.Hardware;
using Xunit;

namespace GeneralPlus.Core.Tests;

/// <summary>
/// The C# side of compiled execution, without a WebAssembly engine: a host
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
        var host = new ExitingHost();
        compiled.Cpu.CompiledCode = host;

        for (int frame = 0; frame < 30; frame++)
        {
            compiled.RunFrame();
            interpreted.RunFrame();
            Assert.Equal(interpreted.Cycles, compiled.Cycles);
            Assert.Equal(interpreted.Instructions, compiled.Instructions);
            Assert.Equal(interpreted.CreateCheckpoint(), compiled.CreateCheckpoint());
        }
        Assert.True(compiled.Cpu.CompiledBlocks > 0);
        Assert.True(host.Runs > 0);
    }

    [Fact]
    public void BlocksThatOnlyExitAreReviewedAgainAfterResting()
    {
        Gpl951xx machine = CreateMachine();
        machine.Cpu.CompiledCode = new ExitingHost();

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
        var host = new ExitingHost();
        machine.Cpu.CompiledCode = host;
        machine.RunFrame();
        machine.RunFrame();
        Assert.True(host.Live.Count > 0);

        machine.Cpu.CompiledCode = null;

        Assert.Empty(host.Live);
        Assert.Equal(host.Installed, host.Released);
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

    /// <summary>A host whose every function exits at its first instruction, so C# runs it.</summary>
    private sealed unsafe class ExitingHost : CompiledCodeHost
    {
        private int _next;

        public HashSet<int> Live { get; } = [];

        public int Installed { get; private set; }

        public int Released { get; private set; }

        public long Runs { get; private set; }

        public override int Install(byte[] module)
        {
            Installed++;
            Live.Add(_next);
            return _next++;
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
            *(int*)(block + UnspCpu.CompiledContext.ExitIndex) = *(int*)(block + UnspCpu.CompiledContext.Start);
            *(int*)(block + UnspCpu.CompiledContext.Looped) = 0;
            return (int)UnspCpu.CompiledExit.Interpret;
        }
    }
}
