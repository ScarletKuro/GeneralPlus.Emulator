// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/cpu/cpu.cpp (MAME u'nSP interpreter).
// Copyright Segher Boessenkool, Ryan Holtz, David Haywood.
// See LICENSE and THIRD_PARTY_NOTICES.md at the repository root.
namespace GeneralPlus.Core.Cpu;

// Extended instructions, prefixed by 0xff80, on registers R8-R15.
public sealed partial class UnspCpu
{
    // TODO: the call conventions and general use of DoBasicAluOps (do_basic_alu_ops in the reference's unsp_other.cpp) could be cleaned up
    // at the moment things like the 'Store' opcode make things more complex than they need to be, and require
    // the passing of a store address each time, they make the regular use of the code a little awkward too tho.

    private void ExecuteExtendedGroup(ushort op)
    {
        ushort ximm = ReadInstructionWord();
        _instructionTiming = ExtendedTimings[ximm];
        AddLpc(1);
        ExecuteExtendedOperation(op, ximm);
    }

    /// <summary>The extended operation named by the second word; PC already points past it.</summary>
    private void ExecuteExtendedOperation(ushort op, ushort ximm)
    {
        switch ((ximm & 0x01f0) >> 4)
        {
            case 0x00:
            case 0x10:
                {
                    // Ext Register
                    // Ra = Ra op Rb
                    // A  = B  op C
                    byte aluop = (byte)((ximm & 0xf000) >> 12);
                    byte rb = (byte)((ximm & 0x000f) >> 0);
                    byte ra = (byte)((ximm & 0x0e00) >> 9);
                    ra = (byte)(ra | ((ximm & 0x0100) >> 5));

                    ushort b = (ushort)(RegisterAt(ra));
                    ushort c = (ushort)(RegisterAt(rb));
                    uint lres = 0;
                    uint storeaddr = b; // dest address for STORE

                    bool write = DoBasicAluOps(aluop, ref lres, b, c, storeaddr, (ra != 7));

                    if (write)
                    {
                        // a = Ra
                        RegisterAt(ra) = (ushort)lres;
                    }

                    return;
                }
            case 0x02:
                {
                    // Ext Push/Pop
                    if ((ximm & 0x8000) != 0)
                    {
                        byte rb = (byte)((ximm & 0x000f) >> 0);
                        byte size = (byte)((ximm & 0x7000) >> 12);
                        byte rx = (byte)((ximm & 0x0e00) >> 9);

                        if (size == 0)
                        {
                            size = 8;
                        }

                        while (size-- != 0)
                        {
                            Push(RegisterAt(((rx--) & 7) + 8), ref RegisterAt(rb));
                        }
                        return;
                    }
                    else
                    {
                        byte rb = (byte)((ximm & 0x000f) >> 0);
                        byte size = (byte)((ximm & 0x7000) >> 12);
                        byte rx = (byte)((ximm & 0x0e00) >> 9);

                        if (size == 0)
                        {
                            size = 8;
                        }

                        while (size-- != 0)
                        {
                            RegisterAt(((++rx) & 7) + 8) = Pop(ref RegisterAt(rb));
                        }
                        return;
                    }
                }
            case 0x04:
            case 0x14:
                {
                    ushort secondImm16 = ReadInstructionWord();
                    AddLpc(1);

                    // Ra = Rb op IMM16
                    // A  = B  op C

                    byte aluop = (byte)((ximm & 0xf000) >> 12);
                    byte rb = (byte)((ximm & 0x000f) >> 0);
                    byte ra = (byte)((ximm & 0x0e00) >> 9);
                    ra = (byte)(ra | ((ximm & 0x0100) >> 5));

                    ushort b = (ushort)(RegisterAt(rb));
                    uint lres = 0;
                    uint storeaddr = 0;// RegisterAt(ra); // dest address for STORE (invalid anyway?)

                    if (aluop == 0xd)
                    {
                        // store is invalid?
                        UnimplementedOpcode(op);
                    }

                    bool write = DoBasicAluOps(aluop, ref lres, b, secondImm16, storeaddr, (ra != 7));

                    if (write)
                    {
                        // a = Ra
                        RegisterAt(ra) = (ushort)lres;
                    }

                    return;
                }

            case 0x06:
            case 0x16:
                {
                    ushort secondImm16 = ReadInstructionWord();
                    AddLpc(1);

                    // Ra = Rb op [A16]
                    // A  = B  op C

                    byte aluop = (byte)((ximm & 0xf000) >> 12);
                    byte rb = (byte)((ximm & 0x000f) >> 0);
                    byte ra = (byte)((ximm & 0x0e00) >> 9);
                    ra = (byte)(ra | ((ximm & 0x0100) >> 5));

                    ushort b = (ushort)(RegisterAt(rb));
                    ushort c = Read16(secondImm16);
                    uint storeaddr = secondImm16; // dest address for STORE
                    uint lres = 0;

                    bool write = DoBasicAluOps(aluop, ref lres, b, c, storeaddr, (ra != 7));

                    if (write)
                    {
                        // a = Ra
                        RegisterAt(ra) = (ushort)lres;
                    }

                    return;
                }

            case 0x07:
            case 0x17:
                {
                    ushort secondImm16 = ReadInstructionWord();
                    AddLpc(1);

                    //[A16] = Ra op Rb
                    // A    = B  op C

                    byte aluop = (byte)((ximm & 0xf000) >> 12);
                    byte rb = (byte)((ximm & 0x000f) >> 0);
                    byte ra = (byte)((ximm & 0x0e00) >> 9);
                    ra = (byte)(ra | ((ximm & 0x0100) >> 5));

                    ushort a = secondImm16;
                    ushort b = (ushort)(RegisterAt(ra));
                    ushort c = (ushort)(RegisterAt(rb));
                    uint lres = 0;
                    uint r2 = a;

                    bool write = DoBasicAluOps(aluop, ref lres, b, c, r2, true);

                    if (write)
                    {
                        Write16(secondImm16, lres);
                    }

                    return;
                }

            case 0x08:
            case 0x09: // Ext Indirect, Rx = Rx op [Ry@]
            case 0x0a:
            case 0x0b: // Ext Indirect, Rx = Rx op ds:[Ry@]
                {
                    ushort r0;
                    ushort r1 = 0;
                    uint r2 = 0;
                    uint lres = 0;

                    ushort aluop = (ushort)((ximm & 0xf000) >> 12);
                    byte ry = (byte)((ximm & 0x0007) + 8);
                    byte rx = (byte)(((ximm & 0x0e00) >> 9) + 8);
                    byte useDs = (byte)(Bit(ximm, 5));
                    byte form = (byte)((ximm & 0x0018) >> 3);

                    r0 = (ushort)(RegisterAt(rx));

                    switch (form)
                    {
                        case 0x0: // Rx, [<ds:>Ry]
                            r2 = (useDs != 0) ? LongRegister(ry) : RegisterAt(ry);
                            if (aluop != 0x0d)
                            {
                                r1 = Read16(r2);
                            }

                            break;
                        case 0x1: // Rx, [<ds:>Ry--]
                            r2 = (useDs != 0) ? LongRegister(ry) : RegisterAt(ry);
                            if (aluop != 0x0d)
                            {
                                r1 = Read16(r2);
                            }

                            RegisterAt(ry) = (ushort)(RegisterAt(ry) - 1);
                            if (RegisterAt(ry) == 0xffff && useDs != 0)
                            {
                                RegisterAt(SrIndex) -= 0x0400;
                            }

                            break;
                        case 0x2: // Rx, [<ds:>Ry++]
                            r2 = (useDs != 0) ? LongRegister(ry) : RegisterAt(ry);
                            if (aluop != 0x0d)
                            {
                                r1 = Read16(r2);
                            }

                            RegisterAt(ry) = (ushort)(RegisterAt(ry) + 1);
                            if (RegisterAt(ry) == 0x0000 && useDs != 0)
                            {
                                RegisterAt(SrIndex) += 0x0400;
                            }

                            break;
                        case 0x3: // Rx, [<ds:>++Ry]
                            RegisterAt(ry) = (ushort)(RegisterAt(ry) + 1);
                            if (RegisterAt(ry) == 0x0000 && useDs != 0)
                            {
                                RegisterAt(SrIndex) += 0x0400;
                            }

                            r2 = (useDs != 0) ? LongRegister(ry) : RegisterAt(ry);
                            if (aluop != 0x0d)
                            {
                                r1 = Read16(r2);
                            }

                            break;
                    }

                    if (DoBasicAluOps(aluop, ref lres, r0, r1, r2, (aluop != 7) ? true : false))
                    {
                        RegisterAt(rx) = (ushort)lres;
                    }

                    return;
                }
            case 0x18:
            case 0x19:
            case 0x1a:
            case 0x1b:
                {
                    // Ext IM6
                    // Rx = Rx op IM6
                    // A  = B  op C

                    byte aluop = (byte)((ximm & 0xf000) >> 12);
                    byte rx = (byte)((ximm & 0x0e00) >> 9);
                    byte imm6 = (byte)((ximm & 0x003f) >> 0);

                    ushort b = (ushort)(RegisterAt(rx + 8));
                    ushort c = imm6;

                    uint storeaddr = 0; // dest address for STORE
                    uint lres = 0;

                    if (aluop == 0xd)
                    {
                        // store is invalid?
                        UnimplementedOpcode(op);
                    }

                    bool write = DoBasicAluOps(aluop, ref lres, b, c, storeaddr, true);

                    if (write)
                    {
                        // A = Rx
                        RegisterAt(rx + 8) = (ushort)lres;
                    }

                    return;
                }

            case 0x0c:
            case 0x0d:
            case 0x0e:
            case 0x0f:
                {
                    // Ext Base+Disp6
                    // Rx = Rx op [BP+IM6]
                    // A  = B  op C

                    byte aluop = (byte)((ximm & 0xf000) >> 12);
                    byte rx = (byte)((ximm & 0x0e00) >> 9);
                    byte imm6 = (byte)((ximm & 0x003f) >> 0);

                    uint addr = (ushort)(RegisterAt(BpIndex) + (imm6 & 0x3f));

                    ushort b = (ushort)(RegisterAt(rx + 8));
                    ushort c = aluop == 0x0d ? (ushort)0 : Read16(addr);

                    uint storeaddr = addr; // dest address for STORE
                    uint lres = 0;

                    bool write = DoBasicAluOps(aluop, ref lres, b, c, storeaddr, true);

                    if (write)
                    {
                        // A = Rx
                        RegisterAt(rx + 8) = (ushort)lres;
                    }

                    return;
                }

            case 0x1c:
            case 0x1d:
            case 0x1e:
            case 0x1f:
                {
                    // Ext A6
                    // Rx = Rx op [A6]
                    // A  = B  op C

                    byte aluop = (byte)((ximm & 0xf000) >> 12);
                    byte rx = (byte)((ximm & 0x0e00) >> 9);
                    byte a6 = (byte)((ximm & 0x003f) >> 0);

                    ushort b = (ushort)(RegisterAt(rx + 8));
                    ushort c = aluop == 0x0d ? (ushort)0 : Read16(a6);

                    uint storeaddr = a6; // dest address for STORE
                    uint lres = 0;

                    bool write = DoBasicAluOps(aluop, ref lres, b, c, storeaddr, true);

                    if (write)
                    {
                        // A = Rx
                        RegisterAt(rx + 8) = (ushort)lres;
                    }

                    return;
                }
        }

        // illegal?
        UnimplementedOpcode(op);
        return;
    }
}
