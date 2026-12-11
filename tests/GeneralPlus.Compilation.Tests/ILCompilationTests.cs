// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Compilation.IL;
using GeneralPlus.CompilationCheck;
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
}
