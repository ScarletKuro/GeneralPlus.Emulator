// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.Machine;

namespace GeneralPlus.CompilationCheck;

/// <summary>
/// Runs a game compiled and interpreted side by side and compares them
/// after every frame: machine time, the frame's audio and the full checkpoint.
/// </summary>
internal static class CompiledVerifier
{
    /// <summary>Returns the first differing frame and what differed, or null when all frames match.</summary>
    public static string? Verify(GameMachines game, BlockCompiler compiler, int frames, out IMachine compiled)
    {
        compiled = game.Create(compiler);
        IMachine interpreted = game.Create(null);
        for (int frame = 0; frame < frames; frame++)
        {
            compiled.RunFrame();
            interpreted.RunFrame();
            string? difference = compiled.Cycles != interpreted.Cycles ? "machine time"
                : !compiled.Audio.SequenceEqual(interpreted.Audio) ? "audio output"
                : !compiled.CreateCheckpoint().AsSpan().SequenceEqual(interpreted.CreateCheckpoint()) ? $"machine state ({DescribeState(compiled, interpreted)})"
                : null;
            if (difference is not null)
            {
                return $"frame {frame + 1}: {difference}";
            }
        }
        return null;
    }

    /// <summary>The CPU differences and the first memory difference behind a state difference, compiled first; other state when none.</summary>
    private static string DescribeState(IMachine compiled, IMachine interpreted)
    {
        var differences = new List<string>();
        Add(differences, "instructions", compiled.Instructions, interpreted.Instructions);
        if (compiled is Gpl951xx compiledChip && interpreted is Gpl951xx interpretedChip)
        {
            Add(differences, "game-code instructions", compiledChip.RomInstructions, interpretedChip.RomInstructions);
        }
        Add(differences, "pc", compiled.Cpu.ProgramCounter, interpreted.Cpu.ProgramCounter);
        ref CpuState left = ref compiled.Cpu.State;
        ref CpuState right = ref interpreted.Cpu.State;
        for (int register = 0; register < CpuRegisters.Length; register++)
        {
            Add(differences, $"register {register}", left.Registers[register], right.Registers[register]);
        }
        Add(differences, "pipeline hazards", left.PipelineHazards, right.PipelineHazards);
        Add(differences, "older pipeline hazards", left.PipelineOlderHazards, right.PipelineOlderHazards);
        Add(differences, "shift buffer", left.ShiftBuffer, right.ShiftBuffer);
        for (uint address = 0; address <= UnspArchitecture.ProgramCounterMask; address++)
        {
            ushort leftWord = compiled.Peek(address);
            ushort rightWord = interpreted.Peek(address);
            if (leftWord != rightWord)
            {
                differences.Add($"memory {address:x6} {leftWord:x4}/{rightWord:x4}");
                break;
            }
        }
        return differences.Count == 0 ? "outside the CPU and memory" : string.Join(", ", differences);
    }

    private static void Add(List<string> differences, string name, ulong compiled, ulong interpreted)
    {
        if (compiled != interpreted)
        {
            differences.Add($"{name} {compiled:x}/{interpreted:x}");
        }
    }
}
