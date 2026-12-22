// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>The operands of one compare instruction of a recorded loop iteration.</summary>
/// <param name="Instruction">Index of the instruction in the iteration.</param>
/// <param name="Left">The value compared.</param>
/// <param name="Right">The value subtracted from it.</param>
internal readonly record struct LoopComparison(int Instruction, ushort Left, ushort Right)
{
    /// <summary>
    /// How many further iterations set the same flags when one operand moves by
    /// <paramref name="step"/> in each and the other stays.
    /// </summary>
    /// <remarks>
    /// All four flags depend only on where the moving operand lies between a few
    /// boundaries: 0 and 0x8000, where an unsigned or signed value wraps, and the
    /// fixed operand and the value after it, each also half the number range away,
    /// where the difference reaches zero or changes sign. A boundary is the first
    /// value past it, going up. Until the operand passes one, no flag changes.
    /// </remarks>
    public long IterationsWithSameFlags(bool leftMoves, ushort step)
    {
        ushort moving = leftMoves ? Left : Right;
        ushort still = leftMoves ? Right : Left;
        bool up = step < 0x8000;
        int distance = 0x10000;
        foreach (int boundary in (ReadOnlySpan<int>)[0, 0x8000, still, still + 1, still + 0x8000, still + 0x8001])
        {
            // How far the operand must move to pass the boundary.
            int gap = up ? (ushort)(boundary - moving - 1) + 1 : (ushort)(moving - boundary) + 1;
            distance = Math.Min(distance, gap);
        }
        int size = up ? step : 0x10000 - step;
        return step == 0 ? long.MaxValue : (distance - 1) / size;
    }
}
