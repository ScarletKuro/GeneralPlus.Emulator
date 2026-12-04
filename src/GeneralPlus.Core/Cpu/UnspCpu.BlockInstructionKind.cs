// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

public sealed partial class UnspCpu
{
    /// <summary>
    /// The form of a block instruction, which selects its handler body in the
    /// block executor's switch. The ALU operation comes from the opcode.
    /// </summary>
    private enum BlockInstructionKind : byte
    {
        AluBpOffset,
        AluImmediate6,
        AluRegister,
        AluImmediate16,
        AluDirect16,
        AluStoreDirect16,
        AluIndirect,
        AluDirect6,
        Jump,
        ControlGroup0,
        Call,
        Push,
        Pop,
        Shifted,
        SignedMultiply,
        Goto,
        Return,
        ExtendedRegister,
        ExtendedImmediate6,
    }
}
