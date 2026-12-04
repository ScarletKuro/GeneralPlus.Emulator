// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>Kind of CPU bus cycle passed to the memory wait-state callback.</summary>
public enum CpuMemoryAccess
{
    /// <summary>Opcode or operand word fetch from the program counter.</summary>
    Instruction,
    /// <summary>Data read by an instruction.</summary>
    Read,
    /// <summary>Data write by an instruction.</summary>
    Write
}
