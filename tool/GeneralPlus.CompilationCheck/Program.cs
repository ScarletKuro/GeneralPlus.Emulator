// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.CompilationCheck;
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.Machine;

// Checks generated code against the interpreter (docs/RECOMPILER.md):
// the regression programs and random programs from hostile states, or one
// game run compiled and interpreted side by side. The host decides the
// compiler (CheckHost): the browser's under Node.js, or the IL compiler
// on the desktop. Exits 1 for bad arguments or no compiler, 2 at the first
// difference.
CheckOptions? options = CheckOptions.Parse(args);
if (options is null)
{
    Console.Error.WriteLine(CheckOptions.Usage);
    return 1;
}
BlockCompiler? compiler = CheckHost.CreateCompiler(programs: options.Game is null);
if (compiler is null)
{
    Console.Error.WriteLine("Compiled code is not available in this runtime.");
    return 1;
}
if (options.Game is null)
{
    int result = RegressionPrograms.Run(compiler);
    return result != 0 ? result : RandomizedPrograms.Run(compiler);
}

byte[]? image = CheckHost.ReadFile(options.Game);
byte[]? save = options.Save is null ? null : CheckHost.ReadFile(options.Save);
if (image is null || (options.Save is not null && save is null))
{
    Console.Error.WriteLine($"Cannot read {(image is null ? options.Game : options.Save)}.");
    return 1;
}
var game = new GameMachines(image, save);
string? difference = CompiledVerifier.Verify(game, compiler, options.Frames, out IMachine machine);
Console.WriteLine($"compiled_blocks={machine.Cpu.CompiledBlocks} uncompilable_blocks={machine.Cpu.UncompilableBlocks} interpreted_again={machine.Cpu.InterpretedAgainBlocks}");
Console.WriteLine(difference is null
    ? $"verified {options.Frames} frames: compiled and interpreted execution match{(machine.Cpu.CompiledBlocks == 0 ? " (no code was compiled)" : "")}"
    : $"compiled execution differs at {difference}");
return difference is null ? 0 : 2;
