// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Compilation.Wasm;

/// <summary>
/// Multiplies and the register numbering of extended instructions.
/// </summary>
internal sealed partial class BlockTranslator
{
    // R4:R3, which every multiply writes.
    private const int ProductLow = 3;
    private const int ProductHigh = 4;

    /// <summary>ds = imm6, rx = ds or ds = rx; the rest of control group 0 in a block is the unsigned multiply.</summary>
    private static bool IsDataSegmentMove(ushort op)
    {
        return (op & 0xffc0) == 0xfe00 || (op & 0xf1f8) is 0xf020 or 0xf028;
    }

    /// <summary>The registers a multiply reads and writes: rA, rB, R3 and R4.</summary>
    private static int MultiplyRegisters(ushort op)
    {
        return (1 << ((op >> 9) & 7)) | (1 << (op & 7)) | (1 << ProductLow) | (1 << ProductHigh);
    }

    /// <summary>The target of an extended register instruction: R0-R15, from bits 11-9 and bit 8.</summary>
    private static int ExtendedTarget(ushort extension)
    {
        return ((extension >> 9) & 7) | ((extension >> 5) & 8);
    }

    /// <summary>
    /// mul rA, rB: R4:R3 = rA * rB, rB signed and rA signed (<c>mul</c>) or
    /// unsigned (<c>mul.us</c>), as ExecuteFxxx100Group and the end of
    /// ExecuteFxxx000Group: their corrections of the unsigned product give its
    /// low 32 bits. No flags change.
    /// </summary>
    private void EmitMultiply(ushort op, bool signedLeft, bool signedRight = true)
    {
        GetRegister((op >> 9) & 7);
        if (signedLeft)
        {
            _code.Op(WasmOp.I32Extend16S);
        }
        GetRegister(op & 7);
        if (signedRight)
        {
            _code.Op(WasmOp.I32Extend16S);
        }
        _code.Op(WasmOp.I32Mul).LocalSet(_result);
        _code.LocalGet(_result).I32Const(16).Op(WasmOp.I32ShrU);
        SetRegister(ProductHigh);
        _code.LocalGet(_result).I32Const(0xffff).Op(WasmOp.I32And);
        SetRegister(ProductLow);
    }
}
