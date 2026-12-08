// SPDX-License-Identifier: GPL-2.0-or-later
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
                : !compiled.CreateCheckpoint().AsSpan().SequenceEqual(interpreted.CreateCheckpoint()) ? "machine state"
                : null;
            if (difference is not null)
            {
                return $"frame {frame + 1}: {difference}";
            }
        }
        return null;
    }
}
