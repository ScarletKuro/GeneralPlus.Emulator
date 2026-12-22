// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>A word a recorded loop iteration read before writing and left changed.</summary>
/// <param name="Address">Word address.</param>
/// <param name="Start">Its value before the iteration.</param>
/// <param name="End">Its value after the iteration.</param>
internal readonly record struct LoopChangedWord(uint Address, ushort Start, ushort End)
{
    /// <summary>What the iteration adds, if the word is a counter.</summary>
    public ushort Step => (ushort)(End - Start);

    /// <summary>The bits the iteration flips, if the word is a toggle.</summary>
    public ushort ToggleMask => (ushort)(Start ^ End);
}
