// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Compilation.IL;
using GeneralPlus.CompilationCheck;
using GeneralPlus.Core.Chips.Gpl951;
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
}
