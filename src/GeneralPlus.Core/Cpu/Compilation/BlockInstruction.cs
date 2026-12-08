// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu.Compilation;

/// <summary>One instruction of a decoded block, as a <see cref="BlockCompiler"/> receives it.</summary>
/// <param name="Kind">The instruction's form.</param>
/// <param name="Opcode">The opcode, or for an extended instruction its extension word.</param>
/// <param name="Operand">
/// The second word of a two-word ALU instruction: its immediate or address.
/// For a return, the low half of <paramref name="Target"/>.
/// </param>
/// <param name="Target">
/// For a return the block followed, the address it predicts: the instruction
/// after the matching call. <see cref="UnspArchitecture.NoTarget"/> otherwise.
/// </param>
/// <param name="Cycles">
/// Cycles including dependency stalls on earlier instructions of the block.
/// The first two instructions depend on how the block is entered; for them
/// this holds the base cycles only, and the CPU supplies their stalls per call
/// (<see cref="CompiledContext.Stall0"/>).
/// </param>
/// <param name="Hazards">
/// The pipeline hazards the instruction leaves for the next two: where the
/// block ends after it, they decide the next block's entry stalls.
/// </param>
/// <param name="Flushes">Whether the instruction empties the pipeline, leaving no hazards.</param>
public readonly record struct BlockInstruction(BlockInstructionKind Kind, ushort Opcode, ushort Operand, uint Target, int Cycles, uint Hazards, bool Flushes);
