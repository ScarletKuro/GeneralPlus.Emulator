// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Compilation.IL;
using GeneralPlus.CompilationCheck;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Cpu.Compilation;
using Xunit;

namespace GeneralPlus.Compilation.Tests;

/// <summary>
/// The compilation check's programs against the IL compiler: every program
/// runs compiled and interpreted (and single-stepped for the random ones),
/// compared at every marker write and frame. They compile after as few runs
/// as WebAssembly does, to cover as much code.
/// </summary>
public sealed class ILCompilationTests
{
    // As soon as WebAssembly compiles: the programs were written for it, and
    // compiling early covers the most code.
    private const int TestThreshold = 64;

    [Fact]
    public void RegressionProgramsMatchInterpretedExecution()
    {
        ILBlockCompiler? compiler = ILBlockCompiler.Create(TestThreshold);
        Assert.NotNull(compiler);

        Assert.Equal(0, RegressionPrograms.Run(compiler));
    }

    [Fact]
    public void RandomProgramsMatchInterpretedAndSteppedExecution()
    {
        ILBlockCompiler? compiler = ILBlockCompiler.Create(TestThreshold);
        Assert.NotNull(compiler);

        Assert.Equal(0, RandomizedPrograms.Run(compiler));
    }

    /// <summary>
    /// A loop that switches the flash bank and restores it, polls the sound
    /// status and adds up what it read: with a channel playing until its sample
    /// ends, or none, compiled code reads the same values, also when the
    /// channel is started on the sound processor instead of through the bus,
    /// between frames or by the host within one.
    /// </summary>
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public void PollingTheBankSwitchAndSoundStatusMatchesInterpretedExecution(bool playing, bool direct, bool duringFrame)
    {
        ILBlockCompiler? compiler = ILBlockCompiler.Create(TestThreshold);
        Assert.NotNull(compiler);
        ushort[] program =
        [
            0x9909, 0x0300, // r4 = 0x300
            0x9511, 0x7810, // loop: r2 = [7810]
            0x9642,         // r3 = 2
            0xd713, 0x7810, // [7810] = r3
            0x9311, 0x7810, // r1 = [7810]
            0xd2c4,         // [r4] = r1
            0xd512, 0x7810, // [7810] = r2
            0x9311, 0x7b8f, // r1 = [7b8f]
            0x0311, 0x0301, // r1 += [0301]
            0xd311, 0x0301, // [0301] = r1
            0xee51,         // jmp loop
        ];
        Gpl951xx compiled = RegressionPrograms.CreateMachine(program);
        Gpl951xx interpreted = RegressionPrograms.CreateMachine(program);
        compiled.Cpu.BlockCompiler = compiler;
        bool stopped = false;

        for (int frame = 0; frame < 30; frame++)
        {
            if (playing && frame == 5)
            {
                foreach (Gpl951xx machine in new[] { compiled, interpreted })
                {
                    if (duringFrame)
                    {
                        machine.SampleInputs = _ =>
                        {
                            machine.SampleInputs = null;
                            StartVoice(machine, direct);
                        };
                    }
                    else
                    {
                        StartVoice(machine, direct);
                    }
                }
            }
            compiled.RunFrame();
            interpreted.RunFrame();
            Assert.Equal(interpreted.CreateCheckpoint(), compiled.CreateCheckpoint());
            stopped |= frame > 5 && compiled.Bus.Read(MemoryBus.SoundStatusRegister) == 0;
        }

        Assert.True(compiled.Cpu.CompiledBlocks > 0);
        Assert.Equal(2, compiled.Bus.Read(0x300));
        Assert.True(stopped);
        Assert.Equal(playing, compiled.Bus.Read(0x301) != 0);
        compiled.Cpu.BlockCompiler = null;
    }

    [Fact]
    public void BlocksCompiledBesideTheEmulationMatchInterpretedExecution()
    {
        ILBlockCompiler? compiler = ILBlockCompiler.Create(TestThreshold, background: true);
        Assert.NotNull(compiler);
        ushort[] program =
        [
            0x9709, 0x0040, // r3 = 0x40
            0x9509, 0x0200, // r2 = 0x200
            0x9909, 0x0300, // r4 = 0x300
            0x9ad2,         // loop: bp = [r2++]
            0xd2d4,         // [r4++] = r1
            0x0243,         // r1 += 3
            0x2641,         // r3 -= 1
            0x4e45,         // jne loop
            0xee4c,         // jmp to the start
        ];
        Gpl951xx compiled = RegressionPrograms.CreateMachine(program);
        Gpl951xx interpreted = RegressionPrograms.CreateMachine(program);
        compiled.Cpu.BlockCompiler = compiler;

        // Which frame first runs compiled code depends on the other thread; no frame may show it.
        int compiledFrames = 0;
        for (int frame = 0; frame < 2000 && compiledFrames < 10; frame++)
        {
            compiled.RunFrame();
            interpreted.RunFrame();
            Assert.Equal(interpreted.CreateCheckpoint(), compiled.CreateCheckpoint());
            compiledFrames += compiled.Cpu.CompiledBlocks > 0 ? 1 : 0;
        }

        Assert.Equal(10, compiledFrames);
        compiled.Cpu.BlockCompiler = null;
    }

    [Fact]
    public void AbandonedCompilationsAreSkipped()
    {
        ILBlockCompiler? compiler = ILBlockCompiler.Create(TestThreshold, background: true);
        Assert.NotNull(compiler);
        BlockInstruction[] block = [new(BlockInstructionKind.AluDirect16, 0x9311, 0x7810, 0, 1, 0, false)]; // r1 = [7810]
        uint[] addresses = [0x8000, 0x8002];
        UnspMemoryLayout layout = Gpl951xx.MemoryLayout;
        using var held = new TranslationBus(open: false);
        using var skipped = new TranslationBus(open: true);
        using var last = new TranslationBus(open: true);

        BlockCompilation? running = compiler.Begin(block, addresses, held, layout);
        BlockCompilation? abandoned = compiler.Begin(block, addresses, skipped, layout);
        BlockCompilation? wanted = compiler.Begin(block, addresses, last, layout);
        Assert.NotNull(running);
        Assert.NotNull(abandoned);
        Assert.NotNull(wanted);
        abandoned.Abandon();
        held.Open();

        Assert.True(SpinWait.SpinUntil(() => wanted.IsCompleted, TimeSpan.FromSeconds(30)));
        Assert.True(running.IsCompleted);
        Assert.True(last.Translated);
        Assert.False(skipped.Translated);
        Assert.False(abandoned.IsCompleted);
    }

    /// <summary>Plays the empty end of the boot ROM once; the flash after it reads as the end marker.</summary>
    private static void StartVoice(Gpl951xx machine, bool direct)
    {
        machine.Bus.Write(0x7c00, 0x8100); // wave address
        machine.Bus.Write(0x7c01, 0x5000); // 16-bit one-shot
        machine.Bus.Write(0x7c03, 0x407f);
        machine.Bus.Write(0x7c05, 0x007f);
        machine.Bus.Write(0x7e00, 2); // phase 0x20000: 70312.5 samples per second
        machine.Bus.Write(0x7e04, 0);
        machine.Bus.Write(0x7b81, 0x7f);
        machine.Bus.Write(0x7b95, 0xffff); // manual envelopes
        if (direct)
        {
            machine.Sound.WriteControl(0, 1);
        }
        else
        {
            machine.Bus.Write(0x7b80, 1);
        }
    }
}
