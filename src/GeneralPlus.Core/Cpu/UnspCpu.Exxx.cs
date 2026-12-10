// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/cpu/cpu.cpp (MAME u'nSP interpreter).
// Copyright Segher Boessenkool, Ryan Holtz, David Haywood.
// See LICENSE and THIRD_PARTY_NOTICES.md at the repository root.
namespace GeneralPlus.Core.Cpu;

// The 0xE opcode group: multiplies, shifts, rotates and bit operations.
public sealed partial class UnspCpu
{
    /// <summary>mul.uu rd, rs: R4:R3 = rd * rs, both unsigned.</summary>
    private void ExecuteUnsignedMultiply(ushort op)
    {
        uint lres = RegisterAt((op >> 9) & 7) * RegisterAt(op & 7);
        RegisterAt(R4Index) = lres >> 16;
        RegisterAt(R3Index) = (ushort)lres;
    }

    private void ExecuteExxxGroup(ushort op)
    {
        // Conditional jumps with condition 0xE were decoded before this point.
        //
        //   BITOP Rd, Rs           1 1 1 0   r r r 0   0 0 b b   0 r r r
        //   BITOP Rd, offset       1 1 1 0   r r r 0   0 1 b b   o o o o
        //   BITOP [Rd], offset     1 1 1 0   r r r 1   1 0 b b   o o o o
        //   BITOP ds:[Rd], offset  1 1 1 0   r r r 1   1 1 b b   o o o o
        //   BITOP [Rd], Rs         1 1 1 0   r r r 1   0 0 b b   0 r r r
        //   BITOP ds:[Rd], Rs      1 1 1 0   r r r 1   0 1 b b   0 r r r
        int rd = (op >> 9) & 7;

        if ((op & 0xf1c8) == 0xe000)
        {
            // BITOP Rd, Rs
            int offset = (int)(RegisterAt(op & 7) & 0xf);
            if (ApplyBitOperation(op, RegisterAt(rd), offset) is uint result)
            {
                RegisterAt(rd) = result;
            }
            return;
        }

        if ((op & 0xf1c0) == 0xe040)
        {
            // BITOP Rd, offset
            if (ApplyBitOperation(op, RegisterAt(rd), op & 0xf) is uint result)
            {
                RegisterAt(rd) = result;
            }
            return;
        }

        if ((op & 0xf1c0) == 0xe180)
        {
            // BITOP [Rd], offset
            ApplyMemoryBitOperation(op, RegisterAt(rd) & 0xffff, op & 0xf);
            return;
        }

        if ((op & 0xf1c0) == 0xe1c0)
        {
            // BITOP ds:[Rd], offset
            ApplyMemoryBitOperation(op, RegisterAt(rd) | ((uint)GetDs() << 16), op & 0xf);
            return;
        }

        if ((op & 0xf1c8) == 0xe100)
        {
            // BITOP [Rd], Rs
            ApplyMemoryBitOperation(op, RegisterAt(rd) & 0xffff, (int)(RegisterAt(op & 7) & 0xf));
            return;
        }

        if ((op & 0xf1c8) == 0xe140)
        {
            // BITOP ds:[Rd], Rs
            ApplyMemoryBitOperation(op, RegisterAt(rd) | ((uint)GetDs() << 16), (int)(RegisterAt(op & 7) & 0xf));
            return;
        }

        if ((op & 0xf1f8) == 0xe008)
        {
            // MUL uu (unsigned * unsigned); with the sign bit clear the opcode is a shift
            // MUL      1 1 1 0*  r r r S*  0 0 0 0   1 r r r     (* = sign bit, fixed here)
            ExecuteUnsignedMultiply(op);
            return;
        }

        // MULS     1 1 1 0*  r r r S*  1 s s s   s r r r    (* = sign bit, fixed here)
        // is not implemented: it reaches UnimplementedOpcode below.

        if ((op & 0xf188) == 0xe108)
        {
            // 16-bit shift   Rd = Rd op Rs   1 1 1 0   r r r 1   0 l l l   1 r r r
            // Only the low five bits of Rs count; rol and ror are not implemented and
            // reach UnimplementedOpcode below.
            int rs = op & 7;
            int shiftCount = (int)(RegisterAt(rs) & 0x1f);
            switch ((op >> 4) & 7)
            {
                case 0x00:
                    {
                        // asr: arithmetic shift right. Registers are 16 bits; the C++
                        // reference stores the sign-extended 32-bit result, which later
                        // leaks into 22-bit addresses built from the register.
                        short rdval = (short)(ushort)RegisterAt(rd);
                        RegisterAt(rd) = (ushort)(uint)(rdval >> shiftCount);
                        return;
                    }

                case 0x01:
                    {
                        // asror: arithmetic shift of Rd from the top of R4:R3, ORed into R3.
                        int rdval = (int)(RegisterAt(rd) << 16);
                        uint res = (uint)(rdval >> shiftCount);
                        RegisterAt(R3Index) |= (ushort)res;
                        RegisterAt(R4Index) = (ushort)(res >> 16);
                        return;
                    }

                case 0x02:
                    {
                        // lsl: logical shift left.
                        uint rdval = (ushort)RegisterAt(rd);
                        RegisterAt(rd) = (ushort)(rdval << shiftCount);
                        return;
                    }

                case 0x03:
                    {
                        // lslor: logical shift left into R4:R3, the carry-out ORed into R4.
                        uint rdval = (ushort)RegisterAt(rd);
                        uint res = rdval << shiftCount;
                        RegisterAt(R3Index) = (ushort)res;
                        RegisterAt(R4Index) |= (ushort)(res >> 16);
                        return;
                    }

                case 0x04:
                    {
                        // lsr: logical shift right.
                        uint rdval = (ushort)RegisterAt(rd);
                        RegisterAt(rd) = (ushort)(rdval >> shiftCount);
                        return;
                    }

                case 0x05:
                    {
                        // lsror: logical shift of Rd from the top of R4:R3, ORed into R3.
                        uint rdval = RegisterAt(rd) << 16;
                        uint res = rdval >> shiftCount;
                        RegisterAt(R3Index) |= (ushort)res;
                        RegisterAt(R4Index) = (ushort)(res >> 16);
                        return;
                    }
            }
        }

        UnimplementedOpcode(op);
    }

    /// <summary>
    /// The bit operation in opcode bits 5-4 (tstb, setb, clrb, invb) on bit
    /// <paramref name="offset"/> of <paramref name="value"/>. Every operation
    /// sets Z when that bit was clear; the result is null for tstb, which
    /// writes nothing back.
    /// </summary>
    private uint? ApplyBitOperation(ushort op, uint value, int offset)
    {
        RegisterAt(SrIndex) &= ~Zero;
        RegisterAt(SrIndex) |= Bit(value, offset) != 0 ? 0 : Zero;
        uint mask = 1u << offset;
        return ((op >> 4) & 3) switch
        {
            1 => value | mask, // setb
            2 => value & ~mask, // clrb
            3 => value ^ mask, // invb
            _ => null, // tstb
        };
    }

    /// <summary>A bit operation on the word at <paramref name="address"/>: read, and written back unless it is tstb.</summary>
    private void ApplyMemoryBitOperation(ushort op, uint address, int offset)
    {
        if (ApplyBitOperation(op, Read16(address), offset) is uint result)
        {
            Write16(address, result);
        }
    }
}
