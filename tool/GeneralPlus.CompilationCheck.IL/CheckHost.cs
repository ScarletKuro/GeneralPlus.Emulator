// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Compilation.IL;
using GeneralPlus.Core.Cpu.Compilation;

namespace GeneralPlus.CompilationCheck;

/// <summary>The desktop host: the IL compiler, and files read directly.</summary>
internal static class CheckHost
{
    // The regression and random programs were written for WebAssembly's
    // threshold; compiling as early covers the most code.
    private const int ProgramThreshold = 64;

    /// <summary>The compiler to check, or null when this runtime cannot run generated code.</summary>
    /// <param name="programs">
    /// Whether it runs the regression and random programs, which then compile
    /// after as few runs as in WebAssembly; games use the shipping threshold.
    /// </param>
    public static BlockCompiler? CreateCompiler(bool programs)
    {
        return ILBlockCompiler.Create(programs ? ProgramThreshold : ILBlockCompiler.DefaultCompileThreshold);
    }

    /// <summary>The bytes of the file at <paramref name="path"/>, or null when there is none.</summary>
    public static byte[]? ReadFile(string path)
    {
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    }
}
