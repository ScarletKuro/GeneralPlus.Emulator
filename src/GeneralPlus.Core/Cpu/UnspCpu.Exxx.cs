// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/cpu/cpu.cpp (MAME u'nSP interpreter).
// Copyright Segher Boessenkool, Ryan Holtz, David Haywood.
// See LICENSE and THIRD_PARTY_NOTICES.md at the repository root.
namespace GeneralPlus.Core.Cpu;

// The 0xE opcode group: multiplies, shifts, rotates and bit operations.
public sealed partial class UnspCpu
{
    private void ExecuteExxxGroup(ushort op)
    {
        // several exxx opcodes have already been decoded as jumps by the time we get here

        //   Register BITOP  BITOP Rd,Rs             1 1 1 0   r r r 0   0 0 b b   0 r r r
        //   Register BITOP  BITOP Rd,offset         1 1 1 0   r r r 0   0 1 b b   o o o o
        //   Memory BITOP    BITOP [Rd], offset      1 1 1 0   r r r 1   1 0 b b   o o o o
        //   Memory BITOP    BITOP ds:[Rd], offset   1 1 1 0   r r r 1   1 1 b b   o o o o
        //   Memory BITOP    BITOP [Rd], Rs          1 1 1 0   r r r 1   0 0 b b   0 r r r
        //   Memory BITOP    BITOP ds:[Rd], Rs       1 1 1 0   r r r 1   0 1 b b   0 r r r

        if (((op & 0xf1c8) == 0xe000))
        {
            // Register BITOP  BITOP Rd,Rs
            byte bitop = (byte)((op & 0x0030) >> 4);
            byte rd = (byte)((op & 0x0e00) >> 9);
            byte rs = (byte)((op & 0x0007) >> 0);

            byte offset = (byte)((RegisterAt(rs) & 0xf));

            RegisterAt(SrIndex) &= ~Zero;
            RegisterAt(SrIndex) |= (Bit(RegisterAt(rd), offset) != 0) ? 0 : Zero;

            switch (bitop)
            {
                case 0x00: // tstb
                    return;

                case 0x01: // setb
                    RegisterAt(rd) = RegisterAt(rd) | (1u << offset);
                    return;

                case 0x02: // clrb
                    RegisterAt(rd) = RegisterAt(rd) & ~(1u << offset);
                    return;

                case 0x03:
                    RegisterAt(rd) ^= 1u << offset;
                    return;
            }
            return;
        }
        else if (((op & 0xf1c0) == 0xe040))
        {
            // Register BITOP  BITOP Rd,offset
            byte bitop = (byte)((op & 0x0030) >> 4);
            byte rd = (byte)((op & 0x0e00) >> 9);
            byte offset = (byte)((op & 0x000f) >> 0);
            RegisterAt(SrIndex) &= ~Zero;
            RegisterAt(SrIndex) |= (Bit(RegisterAt(rd), offset) != 0) ? 0 : Zero;

            switch (bitop)
            {
                case 0x00: // tstb
                    return;

                case 0x01: // setb
                    RegisterAt(rd) = RegisterAt(rd) | (1u << offset);
                    return;

                case 0x02: // clrb
                    RegisterAt(rd) = RegisterAt(rd) & ~(1u << offset);
                    return;

                case 0x03:
                    RegisterAt(rd) ^= 1u << offset;
                    return;
            }
            return;
        }
        else if (((op & 0xf1c0) == 0xe180))
        {
            // Memory BITOP    BITOP [Rd], offset
            byte bitop = (byte)((op & 0x0030) >> 4);
            byte rd = (byte)((op & 0x0e00) >> 9);
            byte offset = (byte)((op & 0x000f) >> 0);
            ushort addr = (ushort)(RegisterAt(rd));
            ushort orig = Read16(addr);
            RegisterAt(SrIndex) &= ~Zero;
            RegisterAt(SrIndex) |= (Bit(orig, offset) != 0) ? 0 : Zero;

            switch (bitop)
            {
                case 0x00: // tstb
                    return;

                case 0x01: // setb
                    Write16(addr, orig | (1u << offset));
                    return;

                case 0x02: // clrb
                    Write16(addr, orig & ~(1u << offset));
                    return;

                case 0x03:
                    Write16(addr, orig ^ (1u << offset));
                    return;
            }
            return;
        }
        else if (((op & 0xf1c0) == 0xe1c0))
        {
            // Memory BITOP    BITOP ds:[Rd], offset
            byte bitop = (byte)((op & 0x0030) >> 4);
            byte rd = (byte)((op & 0x0e00) >> 9);
            byte offset = (byte)((op & 0x000f) >> 0);
            uint addr = (uint)(RegisterAt(rd) | ((uint)GetDs() << 16));
            ushort orig = Read16(addr);
            RegisterAt(SrIndex) &= ~Zero;
            RegisterAt(SrIndex) |= (Bit(orig, offset) != 0) ? 0 : Zero;

            switch (bitop)
            {
                case 0x00: // tstb
                    return;

                case 0x01: // setb
                    Write16(addr, orig | (1u << offset));
                    return;

                case 0x02: // clrb
                    Write16(addr, orig & ~(1u << offset));
                    return;

                case 0x03:
                    Write16(addr, orig ^ (1u << offset));
                    return;
            }
            return;
        }
        else if (((op & 0xf1c8) == 0xe100))
        {
            // Memory BITOP    BITOP [Rd], Rs
            byte bitop = (byte)((op & 0x0030) >> 4);
            byte rd = (byte)((op & 0x0e00) >> 9);
            byte rs = (byte)((op & 0x0007) >> 0);
            byte offset = (byte)(RegisterAt(rs) & 0xf);
            ushort addr = (ushort)RegisterAt(rd);
            ushort orig = Read16(addr);
            RegisterAt(SrIndex) &= ~Zero;
            RegisterAt(SrIndex) |= Bit(orig, offset) != 0 ? 0 : Zero;

            switch (bitop)
            {
                case 0x00: // tstb
                    return;

                case 0x01: // setb
                    Write16(addr, orig | (1u << offset));
                    return;

                case 0x02: // clrb
                    Write16(addr, orig & ~(1u << offset));
                    return;

                case 0x03:
                    Write16(addr, orig ^ (1u << offset));
                    return;
            }
            return;
        }
        else if ((op & 0xf1c8) == 0xe140)
        {
            // Memory BITOP    BITOP ds:[Rd], Rs
            byte bitop = (byte)((op & 0x0030) >> 4);
            byte rd = (byte)((op & 0x0e00) >> 9);
            byte rs = (byte)((op & 0x0007) >> 0);
            byte offset = (byte)((RegisterAt(rs) & 0xf));
            uint addr = RegisterAt(rd) | ((uint)GetDs() << 16);
            ushort orig = Read16(addr);
            RegisterAt(SrIndex) &= ~Zero;
            RegisterAt(SrIndex) |= (Bit(orig, offset) != 0) ? 0 : Zero;

            switch (bitop)
            {
                case 0x00: // tstb
                    return;

                case 0x01: // setb
                    Write16(addr, orig | (1u << offset));
                    return;

                case 0x02: // clrb
                    Write16(addr, orig & ~(1u << offset));
                    return;

                case 0x03:
                    Write16(addr, orig ^ (1u << offset));
                    return;
            }
            return;
        }
        else if ((op & 0xf1f8) == 0xe008)
        {
            // MUL operations
            // MUL      1 1 1 0*  r r r S*  0 0 0 0   1 r r r     (* = sign bit, fixed here)

            // only valid if S is 1, otherwise falls through to shifter

            // MUL uu (unsigned * unsigned)
            ushort opa = (ushort)((op >> 9) & 7);
            ushort opb = (ushort)(op & 7);

            uint lres = RegisterAt(opa) * RegisterAt(opb);
            RegisterAt(R4Index) = lres >> 16;
            RegisterAt(R3Index) = (ushort)lres;

            return;
        }
        else if ((op & 0xf180) == 0xe080)
        {
            // MULS     1 1 1 0*  r r r S*  1 s s s   s r r r    (* = sign bit, fixed here)

            UnimplementedOpcode(op);
            return;
        }
        else if (((op & 0xf188) == 0xe108))
        {
            // 16 bit Shift    1 1 1 0   r r r 1   0 l l l   1 r r r
            byte rd = (byte)((op & 0x0e00) >> 9);
            byte shift = (byte)((op & 0x0070) >> 4);
            byte rs = (byte)((op & 0x0007) >> 0);

            switch (shift)
            {
                case 0x00: // jak_smwm train movement
                    {

                        short rdval = (short)((ushort)RegisterAt(rd));
                        int shiftCount = (int)((RegisterAt(rs) & 0x1f));
                        uint res;
                        res = (uint)(rdval >> shiftCount);

                        // Registers are 16 bits. The C++ reference stores the
                        // sign-extended 32-bit result, which later leaks into
                        // 22-bit addresses built from the register.
                        RegisterAt(rd) = (ushort)res;
                        return;
                    }

                case 0x01: // jak_car2 on starting a game, myac220 'piggy golf' ball movement
                    {

                        int rdval = (int)(RegisterAt(rd) << 16);
                        int shiftCount = (int)((RegisterAt(rs) & 0x1f));
                        uint res = (uint)(rdval >> shiftCount);
                        RegisterAt(R3Index) |= (ushort)res;
                        RegisterAt(R4Index) = (ushort)(res >> 16);

                        return;
                    }

                case 0x02:
                    {

                        uint rdval = (ushort)(RegisterAt(rd));
                        int shiftCount = (int)((RegisterAt(rs) & 0x1f));
                        uint res = (ushort)(rdval << shiftCount);

                        RegisterAt(rd) = res;
                        return;
                    }

                case 0x03:
                    {
                        // wrlshunt uses this

                        uint rdval = (ushort)RegisterAt(rd);
                        int shiftCount = (int)((RegisterAt(rs) & 0x1f));
                        uint res = rdval << shiftCount;
                        RegisterAt(R3Index) = (ushort)res;
                        RegisterAt(R4Index) |= (ushort)(res >> 16);

                        return;
                    }

                case 0x04:
                    {
                        // smartfp loops increasing shift by 4 up to values of 28

                        uint rdval = (ushort)(RegisterAt(rd));
                        int shiftCount = (int)((RegisterAt(rs) & 0x1f));
                        uint res = (ushort)(rdval >> shiftCount);

                        RegisterAt(rd) = res;
                        return;
                    }

                case 0x05:
                    {

                        uint rdval = RegisterAt(rd) << 16;
                        int shiftCount = (int)((RegisterAt(rs) & 0x1f));
                        uint res = rdval >> shiftCount;
                        RegisterAt(R3Index) |= (ushort)res;
                        RegisterAt(R4Index) = (ushort)(res >> 16);

                        return;
                    }

                case 0x06:
                case 0x07:
                {
                    UnimplementedOpcode(op);
                    return;
                }
            }
        }

        UnimplementedOpcode(op);
    }
}
