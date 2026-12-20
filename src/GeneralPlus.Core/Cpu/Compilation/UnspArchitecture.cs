// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu.Compilation;

/// <summary>
/// What generated code relies on about the µ'nSP and this CPU: register
/// numbers in <see cref="CpuRegisters"/> (which starts <see cref="CpuState"/>,
/// 4 bytes a register), flag positions in SR, the program counter's width and
/// the memory the CPU accesses directly, which each chip places as its
/// <see cref="UnspMemoryLayout"/> describes.
/// </summary>
public static class UnspArchitecture
{
    /// <summary>Register number of SP.</summary>
    public const int SpIndex = UnspCpu.SpIndex;
    /// <summary>Register number of BP.</summary>
    public const int BpIndex = UnspCpu.BpIndex;
    /// <summary>Register number of SR: data segment, flags and code segment.</summary>
    public const int SrIndex = UnspCpu.SrIndex;
    /// <summary>Register number of PC.</summary>
    public const int PcIndex = UnspCpu.PcIndex;

    /// <summary>SR bit of the N (negative) flag.</summary>
    public const int NegativeShift = UnspCpu.NegativeShift;
    /// <summary>SR bit of the Z (zero) flag.</summary>
    public const int ZeroShift = UnspCpu.ZeroShift;
    /// <summary>SR bit of the S (signed comparison) flag.</summary>
    public const int SignShift = UnspCpu.SignShift;
    /// <summary>SR bit of the C (carry) flag, the lowest of the four.</summary>
    public const int CarryShift = UnspCpu.CarryShift;

    /// <summary>The 22 bits of a program counter: code segment and PC.</summary>
    public const uint ProgramCounterMask = UnspCpu.ProgramCounterMask;

    /// <summary><see cref="BlockInstruction.Target"/> of an instruction with no predicted target.</summary>
    public const uint NoTarget = UnspCpu.NoTarget;

    /// <summary>Whether a conditional jump is taken, by condition (opcode bits 15..12) and flag state (SR bits 9..6: N Z S C).</summary>
    public static bool JumpTaken(int condition, int flags)
    {
        return UnspCpu.JumpTaken(condition, flags);
    }
}
