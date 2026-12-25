// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

internal sealed partial class LoopReplay
{
    /// <summary>What an <see cref="Operation"/> does.</summary>
    private enum OperationKind : byte
    {
        /// <summary>Destination = the constant right operand.</summary>
        Set,

        /// <summary>Destination = left in the bits of the mask, the constant right operand in the others.</summary>
        Merge,

        /// <summary>Destination = left (code) right, setting the flags of the mask.</summary>
        Arithmetic,

        /// <summary>Destination = left shifted as the code says, through the shift buffer.</summary>
        Shift,

        /// <summary>Destination = the byte that the clock read numbered by the code returns.</summary>
        Clock,

        /// <summary>The iteration goes on only if the jump condition in the code comes out as the right operand says.</summary>
        Jump
    }

    /// <summary>One step of the part of an iteration that depends on the clock.</summary>
    /// <param name="Kind">What it does.</param>
    /// <param name="Code">ALU operation, shift form, jump condition or clock read, by kind.</param>
    /// <param name="Destination">Slot written, or <see cref="None"/>.</param>
    /// <param name="Left">Slot of the left operand, or <see cref="None"/> for the constant.</param>
    /// <param name="LeftValue">The left operand when it is a constant.</param>
    /// <param name="Right">Slot of the right operand, or <see cref="None"/> for the constant.</param>
    /// <param name="RightValue">The right operand when it is a constant.</param>
    /// <param name="Mask">Flags set, or bits taken from the left operand, by kind.</param>
    private readonly record struct Operation(OperationKind Kind, int Code, int Destination, int Left, ushort LeftValue,
        int Right, ushort RightValue, ushort Mask);
}
