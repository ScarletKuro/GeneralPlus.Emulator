// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.Hardware;

namespace GeneralPlus.CompilationCheck;

/// <summary>
/// Runs a game compiled and interpreted side by side and compares them
/// after every frame: machine time, the frame's audio and the full checkpoint.
/// </summary>
internal static class CompiledVerifier
{
    /// <summary>Returns the first differing frame and what differed, or null when all frames match.</summary>
    public static string? Verify(GameMachines game, BlockCompiler compiler, int frames, out Gpl951xx compiled)
    {
        compiled = game.Create(compiler);
        Gpl951xx interpreted = game.Create(null);
        for (int frame = 0; frame < frames; frame++)
        {
            compiled.RunFrame();
            interpreted.RunFrame();
            string? difference = compiled.Cycles != interpreted.Cycles ? "machine time"
                : !compiled.Audio.SequenceEqual(interpreted.Audio) ? "audio output"
                : !compiled.CreateCheckpoint().AsSpan().SequenceEqual(interpreted.CreateCheckpoint()) ? "machine state (" + DescribeState(compiled, interpreted) + ")"
                : null;
            if (difference is not null)
            {
                return $"frame {frame + 1}: {difference}";
            }
        }
        return null;
    }

    /// <summary>The CPU and RAM differences behind a state difference, compiled first; other state when none.</summary>
    private static string DescribeState(Gpl951xx compiled, Gpl951xx interpreted)
    {
        var differences = new List<string>();
        Add(differences, "instructions", compiled.Instructions, interpreted.Instructions);
        Add(differences, "game-code instructions", compiled.RomInstructions, interpreted.RomInstructions);
        Add(differences, "pc", compiled.Cpu.ProgramCounter, interpreted.Cpu.ProgramCounter);
        ref CpuState left = ref compiled.Cpu.State;
        ref CpuState right = ref interpreted.Cpu.State;
        for (int register = 0; register < CpuRegisters.Length; register++)
        {
            Add(differences, $"register {register}", left.Registers[register], right.Registers[register]);
        }
        Add(differences, "pipeline hazards", left.PipelineHazards, right.PipelineHazards);
        Add(differences, "older pipeline hazards", left.PipelineOlderHazards, right.PipelineOlderHazards);
        Add(differences, "cycle budget", (ulong)(uint)left.CycleBudget, (ulong)(uint)right.CycleBudget);
        Add(differences, "shift buffer", left.ShiftBuffer, right.ShiftBuffer);
        ushort[] leftMemory = compiled.Bus.Memory;
        ushort[] rightMemory = interpreted.Bus.Memory;
        int word = leftMemory.AsSpan().CommonPrefixLength(rightMemory);
        if (word < leftMemory.Length)
        {
            differences.Add($"memory {word:x4} {leftMemory[word]:x4}/{rightMemory[word]:x4}");
        }
        return differences.Count == 0 ? "outside the CPU and RAM" : string.Join(", ", differences);
    }

    private static void Add(List<string> differences, string name, ulong compiled, ulong interpreted)
    {
        if (compiled != interpreted)
        {
            differences.Add($"{name} {compiled:x}/{interpreted:x}");
        }
    }
}
