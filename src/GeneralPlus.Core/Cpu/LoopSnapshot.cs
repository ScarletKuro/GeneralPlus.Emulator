// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>What <see cref="LoopReplay"/> needs to know of the machine between two recorded instructions.</summary>
/// <param name="Registers">The registers.</param>
/// <param name="ShiftBuffer">The shift buffer in use.</param>
/// <param name="Word">The word at the last address the instruction just executed accessed, if it did.</param>
internal readonly record struct LoopSnapshot(CpuRegisters Registers, uint ShiftBuffer, ushort Word);
