// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/cpu/cpu.cpp (MAME u'nSP interpreter).
// Copyright Segher Boessenkool, Ryan Holtz, David Haywood.
// See LICENSE and THIRD_PARTY_NOTICES.md at the repository root.
using System.Numerics;
namespace GeneralPlus.Core.Cpu;

// The 0xF opcode groups: segment and flag moves, interrupts, DIVQ, MULS and the remaining control operations.
public sealed partial class UnspCpu
{
    private void ExecuteFxxx000Group(ushort op)
    {
        //                          |   | |
        // DS16     1 1 1 1   1 1 1 0   0 0 i i   i i i i
        // DS Reg   1 1 1 1   - - - 0   0 0 1 0   w r r r
        // FR Reg   1 1 1 1   - - - 0   0 0 1 1   w r r r

        // FR = 'inner flag register' on ISA1.2+
        // does this mean 1.2+ do not store the registers in the upper bits of SR, or is this something else?
        // smartfp IRQ4 reads this and puts in on the stack

        if (((op & 0xffc0) == 0xfe00) && IsaVersion >= 12)
        {
            // ds = imm6
            SetDs((ushort)(op & 0x003f));
            return;
        }

        if (((op & 0xf1f8) == 0xf020) && IsaVersion >= 12)
        {
            // rx = ds
            RegisterAt(op & 0x7) = GetDs();
            return;
        }

        if (((op & 0xf1f8) == 0xf028) && IsaVersion >= 12)
        {
            // ds = rx
            SetDs((ushort)RegisterAt(op & 0x7));
            return;
        }

        if (((op & 0xf1f8) == 0xf030) && IsaVersion >= 12)
        {
            RegisterAt(op & 0x7) = GetFr();
            return;
        }

        if (((op & 0xf1f8) == 0xf038) && IsaVersion >= 12)
        {
            SetFr((ushort)RegisterAt(op & 0x7));
            return;
        }

        // everything else falls through to the multiply

        // MUL us ( signed * unsigned )
        // MUL      1 1 1 1*  r r r 0*  0 0 0 0   1 r r r     (** = sign bits, fixed here)

        ushort opa = (ushort)((op >> 9) & 7);
        ushort opb = (ushort)(op & 7);

        uint lres = RegisterAt(opa) * RegisterAt(opb);
        if ((RegisterAt(opb) & 0x8000) != 0)
        {
            lres -= RegisterAt(opa) << 16;
        }
        RegisterAt(R4Index) = lres >> 16;
        RegisterAt(R3Index) = (ushort)lres;

        return;
    }

    private void ExecuteFxxx001Group(ushort op)
    {
        //                             |   | |
        // CALL16      1 1 1 1   - - 0 0   0 1 a a   a a a a   (+imm16)

        if ((op & 0xf3c0) == 0xf040)
        {

            ushort r1 = ReadInstructionWord();
            AddLpc(1);
            Push(RegisterAt(PcIndex), ref RegisterAt(SpIndex));
            Push(RegisterAt(SrIndex), ref RegisterAt(SpIndex));
            RegisterAt(PcIndex) = r1;
            RegisterAt(SrIndex) &= 0xffc0;
            RegisterAt(SrIndex) = (uint)(RegisterAt(SrIndex) | (uint)(op & 0x3f));
            return;
        }
        // MEM bitop   1 1 1 1   - D 1 0   0 1 b b   o o o o   (+imm16)   ( BITOP {ds:}[A16],offset )
        else if (((op & 0xf3c0) == 0xf240) && IsaVersion >= 20)
        {
            byte bitop = (byte)((op & 0x0030) >> 4);
            byte offset = (byte)((op & 0x000f) >> 0);
            byte d = (byte)((op & 0x0400) >> 10);
            ushort imm16 = ReadInstructionWord();
            AddLpc(1);

            if ((d) != 0)
            {
                uint addr = (uint)(imm16 | ((uint)GetDs() << 16));
                ushort orig = Read16(addr);

                // manual seems to indicate that the zero flag always gets changed based on original value
                // even for opcodes other than tstb
                RegisterAt(SrIndex) &= ~Zero;
                RegisterAt(SrIndex) |= (Bit(orig, offset) != 0) ? 0 : Zero;

                switch (bitop)
                {
                    case 0x0: // tstb
                        {
                            // handled above
                            break;
                        }
                    case 0x1: // setb    (bkrankp uses this)
                        {
                            Write16(addr, orig | (1u << offset));
                            break;
                        }
                    case 0x2: // clrb
                        {
                            Write16(addr, orig & ~(1u << offset));
                            break;
                        }

                    case 0x3: // invb
                        {
                            Write16(addr, orig ^ (1u << offset));
                            break;
                        }
                }
            }
            else
            {
                ushort orig = Read16(imm16);

                // manual seems to indicate that the zero flag always gets changed based on original value
                // even for opcodes other than tstb
                RegisterAt(SrIndex) &= ~Zero;
                RegisterAt(SrIndex) |= (Bit(orig, offset) != 0) ? 0 : Zero;

                switch (bitop)
                {
                    case 0x0: // tstb
                        {
                            // handled above
                            break;
                        }
                    case 0x1: // setb    (bkrankp uses this)
                        {
                            Write16(imm16, orig | (1u << offset));
                            break;
                        }
                    case 0x2: // clrb
                        {
                            Write16(imm16, orig & ~(1u << offset));
                            break;
                        }

                    case 0x3: // invb
                        {
                            Write16(imm16, orig ^ (1u << offset));
                            break;
                        }
                }
            }

            return;
        }

        UnimplementedOpcode(op);
        return;
    }

    private void ExecuteFxxx010Group(ushort op)
    {
        //                         |   | |
        // JMPF    1 1 1 1   1 1 1 0   1 0 a a   a a a a    (+imm16)

        if ((op & 0xffc0) == 0xfe80) // apparently 1.2 and above, but jak_capb needs it and otherwise seems 1.0 / 1.1?
        {
            uint origin = RegisterProgramCounter;
            RegisterAt(PcIndex) = ReadInstructionWord();
            RegisterAt(SrIndex) &= 0xffc0;
            RegisterAt(SrIndex) = (uint)(RegisterAt(SrIndex) | (uint)(op & 0x3f));
            // Loops also close with a far jump back; only loop observation reads this.
            if (RegisterProgramCounter < origin)
            {
                _instructionAccess |= AccessBackwardBranch;
            }
            return;
        }

        // signed * unsigned  (size 16,1,2,3,4,5,6,7)
        // MULS    1 1 1 1*  r r r 0*  1 0*s s   s r r r    (1* = sign bit, 0* = sign bit 0* = upper size bit)

        // MULS us with upper size bit not set

        UnimplementedOpcode(op);
    }

    private void ExecuteFxxx011Group(ushort op)
    {
        //                         |   | |
        // JMPR    1 1 1 1   1 1 1 0   1 1 - -   - - - -
        if (((op & 0xffc0) == 0xfec0) && IsaVersion >= 12)
        {

            RegisterAt(PcIndex) = RegisterAt(R3Index);
            RegisterAt(SrIndex) &= 0xffc0;
            RegisterAt(SrIndex) |= RegisterAt(R4Index) & 0x3f;
            return;
        }

        // signed * unsigned  (size 8,9,10,11,12,13,14,15)
        // MULS    1 1 1 1*  r r r 0*  1 1*s s   s r r r    (1* = sign bit, 0* = sign bit 1* = upper size bit)

        // MULS us with upper size bit set

        UnimplementedOpcode(op);
    }

    private void ExecuteFxxx100Group(ushort op)
    {
        //                          |   | |
        // signed * signed
        // MUL      1 1 1 1*  r r r 1*  0 0 0 0   1 r r r     (** = sign bits, fixed here)

        if ((op & 0xf1f8) == 0xf108)
        {
            ushort opa = (ushort)((op >> 9) & 7);
            ushort opb = (ushort)(op & 7);

            uint lres = RegisterAt(opa) * RegisterAt(opb);
            if ((RegisterAt(opb) & 0x8000) != 0)
            {
                lres -= RegisterAt(opa) << 16;
            }
            if ((RegisterAt(opa) & 0x8000) != 0)
            {
                lres -= RegisterAt(opb) << 16;
            }
            RegisterAt(R4Index) = lres >> 16;
            RegisterAt(R3Index) = (ushort)lres;

            return;
        }

        UnimplementedOpcode(op);
    }

    private void ExecuteDivq()
    {
        if (State.DivisionBit == uint.MaxValue)
        {
            State.DivisionBit = 15;
            State.DivisionDividend = (RegisterAt(R4Index) << 16) | RegisterAt(R3Index);
            State.DivisionDivisor = RegisterAt(R2Index);
            State.DivisionAccumulator = 0;
        }
        State.Aq = Bit(State.DivisionAccumulator, 31);
        if ((State.Aq) != 0)
        {
            State.DivisionAccumulator += State.DivisionAccumulator + Bit(State.DivisionDividend, 15) + State.DivisionDivisor;
        }
        else
        {
            State.DivisionAccumulator += State.DivisionAccumulator + Bit(State.DivisionDividend, 15) - State.DivisionDivisor;
        }
        State.DivisionDividend <<= 1;
        State.DivisionDividend++;
        State.DivisionDividend ^= Bit(State.DivisionAccumulator, 31);
        RegisterAt(R3Index) = (ushort)State.DivisionDividend;
        State.DivisionBit--;
    }

    private void ExecuteFxxx101Group(ushort op)
    {
        // FIR_MOV   1 1 1 1   - - - 1   0 1 0 0   0 1 0 f
        // Fraction  1 1 1 1   - - - 1   0 1 0 0   0 1 1 f
        // SECBANK   1 1 1 1   - - - 1   0 1 0 0   1 0 1 S
        // NESTMODE  1 1 1 1   - - - 1   0 1 0 0   1 1 N 1
        // CALLR     1 1 1 1   - - - 1   0 1 1 -   - 0 0 1
        // DIVS      1 1 1 1   - - - 1   0 1 1 -   - 0 1 0
        // DIVQ      1 1 1 1   - - - 1   0 1 1 -   - 0 1 1
        // EXP       1 1 1 1   - - - 1   0 1 1 -   - 1 0 0

        switch (op)
        {
            case 0xf146:
            case 0xf346:
            case 0xf546:
            case 0xf746:
            case 0xf946:
            case 0xfb46:
            case 0xfd46:
            case 0xff46:
                State.Fraction = 0;
                return;

            case 0xf147:
            case 0xf347:
            case 0xf547:
            case 0xf747:
            case 0xf947:
            case 0xfb47:
            case 0xfd47:
            case 0xff47:
                State.Fraction = 1;
                return;

            case 0xf14a:
            case 0xf34a:
            case 0xf54a:
            case 0xf74a:
            case 0xf94a:
            case 0xfb4a:
            case 0xfd4a:
            case 0xff4a:
                if ((State.Bank) != 0)
                {
                    (RegisterAt(R1Index), State.SecondaryBank[SecondaryR1Index]) = (State.SecondaryBank[SecondaryR1Index], RegisterAt(R1Index));
                    (RegisterAt(R2Index), State.SecondaryBank[SecondaryR2Index]) = (State.SecondaryBank[SecondaryR2Index], RegisterAt(R2Index));
                    (RegisterAt(R3Index), State.SecondaryBank[SecondaryR3Index]) = (State.SecondaryBank[SecondaryR3Index], RegisterAt(R3Index));
                    (RegisterAt(R4Index), State.SecondaryBank[SecondaryR4Index]) = (State.SecondaryBank[SecondaryR4Index], RegisterAt(R4Index));
                }
                State.Bank = 0;
                return;

            case 0xf14b:
            case 0xf34b:
            case 0xf54b:
            case 0xf74b:
            case 0xf94b:
            case 0xfb4b:
            case 0xfd4b:
            case 0xff4b:
                if (State.Bank == 0)
                {
                    (RegisterAt(R1Index), State.SecondaryBank[SecondaryR1Index]) = (State.SecondaryBank[SecondaryR1Index], RegisterAt(R1Index));
                    (RegisterAt(R2Index), State.SecondaryBank[SecondaryR2Index]) = (State.SecondaryBank[SecondaryR2Index], RegisterAt(R2Index));
                    (RegisterAt(R3Index), State.SecondaryBank[SecondaryR3Index]) = (State.SecondaryBank[SecondaryR3Index], RegisterAt(R3Index));
                    (RegisterAt(R4Index), State.SecondaryBank[SecondaryR4Index]) = (State.SecondaryBank[SecondaryR4Index], RegisterAt(R4Index));
                }
                State.Bank = 1;
                return;

            case 0xf14d:
            case 0xf34d:
            case 0xf54d:
            case 0xf74d:
            case 0xf94d:
            case 0xfb4d:
            case 0xfd4d:
            case 0xff4d:
                State.NestedInterrupts = 0;
                return;

            case 0xf14f:
            case 0xf34f:
            case 0xf54f:
            case 0xf74f:
            case 0xf94f:
            case 0xfb4f:
            case 0xfd4f:
            case 0xff4f:
                State.NestedInterrupts = 1;
                return;

            case 0xf144:
            case 0xf344:
            case 0xf544:
            case 0xf744:
            case 0xf944:
            case 0xfb44:
            case 0xfd44:
            case 0xff44:
                State.FirMove = 1;
                return;

            case 0xf145:
            case 0xf345:
            case 0xf545:
            case 0xf745:
            case 0xf945:
            case 0xfb45:
            case 0xfd45:
            case 0xff45:
                State.FirMove = 0;
                return;

            case 0xf161:
            case 0xf361:
            case 0xf561:
            case 0xf761:
            case 0xf961:
            case 0xfb61:
            case 0xfd61:
            case 0xff61:
            case 0xf169:
            case 0xf369:
            case 0xf569:
            case 0xf769:
            case 0xf969:
            case 0xfb69:
            case 0xfd69:
            case 0xff69:
            case 0xf171:
            case 0xf371:
            case 0xf571:
            case 0xf771:
            case 0xf971:
            case 0xfb71:
            case 0xfd71:
            case 0xff71:
            case 0xf179:
            case 0xf379:
            case 0xf579:
            case 0xf779:
            case 0xf979:
            case 0xfb79:
            case 0xfd79:
            case 0xff79:
                {
                    uint addr = RegisterAt(R3Index) | ((RegisterAt(R4Index) & 0x3f) << 16);
                    Push(RegisterAt(PcIndex), ref RegisterAt(SpIndex));
                    Push(RegisterAt(SrIndex), ref RegisterAt(SpIndex));
                    RegisterAt(PcIndex) = addr & 0x0000ffff;
                    RegisterAt(SrIndex) &= 0xffc0;
                    RegisterAt(SrIndex) |= ((addr & 0x003f0000) >> 16);
                    return;
                }

            case 0xf162:
            case 0xf362:
            case 0xf562:
            case 0xf762:
            case 0xf962:
            case 0xfb62:
            case 0xfd62:
            case 0xff62:
            case 0xf16a:
            case 0xf36a:
            case 0xf56a:
            case 0xf76a:
            case 0xf96a:
            case 0xfb6a:
            case 0xfd6a:
            case 0xff6a:
            case 0xf172:
            case 0xf372:
            case 0xf572:
            case 0xf772:
            case 0xf972:
            case 0xfb72:
            case 0xfd72:
            case 0xff72:
            case 0xf17a:
            case 0xf37a:
            case 0xf57a:
            case 0xf77a:
            case 0xf97a:
            case 0xfb7a:
            case 0xfd7a:
            case 0xff7a:

                UnimplementedOpcode(op);
                return;

            case 0xf163:
            case 0xf363:
            case 0xf563:
            case 0xf763:
            case 0xf963:
            case 0xfb63:
            case 0xfd63:
            case 0xff63:
            case 0xf16b:
            case 0xf36b:
            case 0xf56b:
            case 0xf76b:
            case 0xf96b:
            case 0xfb6b:
            case 0xfd6b:
            case 0xff6b:
            case 0xf173:
            case 0xf373:
            case 0xf573:
            case 0xf773:
            case 0xf973:
            case 0xfb73:
            case 0xfd73:
            case 0xff73:
            case 0xf17b:
            case 0xf37b:
            case 0xf57b:
            case 0xf77b:
            case 0xf97b:
            case 0xfb7b:
            case 0xfd7b:
            case 0xff7b:
                ExecuteDivq();
                return;

            case 0xf164:
            case 0xf364:
            case 0xf564:
            case 0xf764:
            case 0xf964:
            case 0xfb64:
            case 0xfd64:
            case 0xff64:
            case 0xf16c:
            case 0xf36c:
            case 0xf56c:
            case 0xf76c:
            case 0xf96c:
            case 0xfb6c:
            case 0xfd6c:
            case 0xff6c:
            case 0xf174:
            case 0xf374:
            case 0xf574:
            case 0xf774:
            case 0xf974:
            case 0xfb74:
            case 0xfd74:
            case 0xff74:
            case 0xf17c:
            case 0xf37c:
            case 0xf57c:
            case 0xf77c:
            case 0xf97c:
            case 0xfb7c:
            case 0xfd7c:
            case 0xff7c:
                {
                    ushort r4 = (ushort)(RegisterAt(R4Index));

                    if ((r4 & 0x8000) != 0)
                    {
                        RegisterAt(R2Index) = (uint)((BitOperations.LeadingZeroCount((uint)(ushort)~r4) - 16) - 1);
                    }
                    else
                    {
                        RegisterAt(R2Index) = (uint)((BitOperations.LeadingZeroCount((uint)r4) - 16) - 1);
                    }

                    return;
                }

            default:
                {
                    ExecuteFxxx101Base(op);
                    return;
                }
        }
    }

    private void ExecuteFxxx101Base(ushort op)
    {
        //                           |   | |
        // INT SET   1 1 1 1   - - - 1   0 1 0 0   0 0 F I
        // BREAK     1 1 1 1   - - - 1   0 1 1 -   - 0 0 0
        // NOP       1 1 1 1   - - - 1   0 1 1 -   - 1 0 1

        // IRQ       1 1 1 1   - - - 1   0 1 0 0   1 0 0 I
        // FIRQ      1 1 1 1   - - - 1   0 1 0 0   1 1 F 0

        switch (op)
        {
            case 0xf140:
            case 0xf340:
            case 0xf540:
            case 0xf740:
            case 0xf940:
            case 0xfb40:
            case 0xfd40:
            case 0xff40:
                State.EnableIrq = 0;
                State.EnableFiq = 0;
                return;

            case 0xf141:
            case 0xf341:
            case 0xf541:
            case 0xf741:
            case 0xf941:
            case 0xfb41:
            case 0xfd41:
            case 0xff41:
                State.EnableIrq = 1;
                State.EnableFiq = 0;
                return;

            case 0xf142:
            case 0xf342:
            case 0xf542:
            case 0xf742:
            case 0xf942:
            case 0xfb42:
            case 0xfd42:
            case 0xff42:
                State.EnableIrq = 0;
                State.EnableFiq = 1;
                return;

            case 0xf143:
            case 0xf343:
            case 0xf543:
            case 0xf743:
            case 0xf943:
            case 0xfb43:
            case 0xfd43:
            case 0xff43:
                State.EnableIrq = 1;
                State.EnableFiq = 1;
                return;

            case 0xf144:
            case 0xf344:
            case 0xf544:
            case 0xf744:
            case 0xf944:
            case 0xfb44:
            case 0xfd44:
            case 0xff44:
                State.FirMove = 1;
                return;

            case 0xf145:
            case 0xf345:
            case 0xf545:
            case 0xf745:
            case 0xf945:
            case 0xfb45:
            case 0xfd45:
            case 0xff45:
                State.FirMove = 0;
                return;

            case 0xf160:
            case 0xf360:
            case 0xf560:
            case 0xf760:
            case 0xf960:
            case 0xfb60:
            case 0xfd60:
            case 0xff60:
            case 0xf168:
            case 0xf368:
            case 0xf568:
            case 0xf768:
            case 0xf968:
            case 0xfb68:
            case 0xfd68:
            case 0xff68:
            case 0xf170:
            case 0xf370:
            case 0xf570:
            case 0xf770:
            case 0xf970:
            case 0xfb70:
            case 0xfd70:
            case 0xff70:
            case 0xf178:
            case 0xf378:
            case 0xf578:
            case 0xf778:
            case 0xf978:
            case 0xfb78:
            case 0xfd78:
            case 0xff78:
                // break (call vector fff5?)
                UnimplementedOpcode(op);
                return;

            case 0xf165:
            case 0xf365:
            case 0xf565:
            case 0xf765:
            case 0xf965:
            case 0xfb65:
            case 0xfd65:
            case 0xff65:
            case 0xf16d:
            case 0xf36d:
            case 0xf56d:
            case 0xf76d:
            case 0xf96d:
            case 0xfb6d:
            case 0xfd6d:
            case 0xff6d:
            case 0xf175:
            case 0xf375:
            case 0xf575:
            case 0xf775:
            case 0xf975:
            case 0xfb75:
            case 0xfd75:
            case 0xff75:
            case 0xf17d:
            case 0xf37d:
            case 0xf57d:
            case 0xf77d:
            case 0xf97d:
            case 0xfb7d:
            case 0xfd7d:
            case 0xff7d:
                // nothing
                return;

            // these are in code that otherwise seems like ISA1.0 / 1.1 (jak_disf for example) but spec says it's only in ISA 1.2?
            case 0xf148:
            case 0xf348:
            case 0xf548:
            case 0xf748:
            case 0xf948:
            case 0xfb48:
            case 0xfd48:
            case 0xff48:
                State.EnableIrq = 0;
                return;

            case 0xf149:
            case 0xf349:
            case 0xf549:
            case 0xf749:
            case 0xf949:
            case 0xfb49:
            case 0xfd49:
            case 0xff49:
                State.EnableIrq = 1;
                return;

            case 0xf14c:
            case 0xf34c:
            case 0xf54c:
            case 0xf74c:
            case 0xf94c:
            case 0xfb4c:
            case 0xfd4c:
            case 0xff4c:
                State.EnableFiq = 0;
                return;

            case 0xf14e:
            case 0xf34e:
            case 0xf54e:
            case 0xf74e:
            case 0xf94e:
            case 0xfb4e:
            case 0xfd4e:
            case 0xff4e:
                State.EnableFiq = 1;
                return;

            default:
                UnimplementedOpcode(op);
                return;
        }
    }

    private void ExecuteFxxx110Group(ushort op)
    {
        //uint len = 1;

        // some sources say this is FFc0, but smartfp clearly uses ff80
        // EXTOP   1 1 1 1   1 1 1 1   1 0 0 0   0 0 0 0    (+16 bit imm)
        if ((op == 0xff80) && IsaVersion >= 20)
        {
            {
                ExecuteExtendedGroup(op);
                return;
            }
        }

        //                         |   | |
        // signed * signed  (size 16,1,2,3,4,5,6,7)
        // MULS    1 1 1 1*  r r r 1*  1 0*s s   s r r r    (1* = sign bit, 1* = sign bit 0* = upper size bit)

        // MULS ss with upper size bit not set
        ushort size = (ushort)((((op >> 3) & 7) != 0) ? ((op >> 3) & 7) : 16);
        ushort rd = (ushort)((op >> 9) & 7);
        ushort rs = (ushort)(op & 7);
        ExecuteMulsSs(rd, rs, size);
    }

    private void ExecuteMulsSs(ushort rd, ushort rs, ushort size)
    {
        uint rdv = RegisterAt(rd);
        uint rsv = RegisterAt(rs);
        long lres = 0;
        // Operands of one MULS; at most 16 words, so they live on the stack.
        Span<ushort> values = stackalloc ushort[16];
        for (ushort i = 0; i < size; i++)
        {
            int before = _memoryWaits;
            values[i] = Read16(rdv + i);
            int leftWait = _memoryWaits - before;
            before = _memoryWaits;
            ushort rhs = Read16(rsv + i);
            int rightWait = _memoryWaits - before;
            if ((MemoryRegion?.Invoke(rdv + i) ?? 0) != (MemoryRegion?.Invoke(rsv + i) ?? 0))
            {
                _memoryWaits -= Math.Min(leftWait, rightWait);
            }
            uint tres = (uint)(values[i] * rhs);
            if ((values[i] & 0x8000) != 0)
            {
                tres -= (uint)(rhs << 16);
            }
            if ((rhs & 0x8000) != 0)
            {
                tres -= (uint)(values[i] << 16);
            }
            lres += (long)(int)tres;
        }
        ShiftContext = 0;
        if ((State.FirMove) != 0)
        {
            for (ushort i = (ushort)(size - 1); i > 0; i--)
            {
                Write16(rdv + i, values[i - 1]);
            }
        }
        RegisterAt(rd) += size;
        RegisterAt(rs) += size;
        RegisterAt(R4Index) = (ushort)(lres >> 16);
        RegisterAt(R3Index) = (ushort)lres;
    }

    private void ExecuteFxxx111Group(ushort op)
    {
        //uint len = 1;
        //                         |   | |

        // signed * signed  (size 8,9,10,11,12,13,14,15)
        // MULS    1 1 1 1*  r r r 1*  1 1*s s   s r r r    (1* = sign bit, 1* = sign bit 1* = upper size bit)

        // MULS ss with upper size bit set.
        ushort rd = (ushort)((op >> 9) & 7);
        ushort rs = (ushort)(op & 7);
        ExecuteMulsSs(rd, rs, (ushort)(((op >> 3) & 7) + 8));
    }
}
