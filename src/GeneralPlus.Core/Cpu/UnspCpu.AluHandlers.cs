// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>
/// One handler per defined ALU operation and operand form, each passing its
/// operation as a constant to the shared form body in UnspCpu.Dispatch.cs.
/// The bodies are inlined, so the JIT folds the operation switch of
/// do_basic_alu_ops away; semantics stay in that one method.
/// </summary>
/// <remarks>
/// These are plain methods rather than generics over the operation: Mono's
/// WebAssembly AOT compiler cannot compile generic instantiations reached
/// only through function pointers and would interpret them. WebAssembly
/// gains nothing from the constants; the desktop JIT does.
/// </remarks>
public sealed partial class UnspCpu
{
    private static uint AddBpOffset(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluBpOffset(op, pc, 0x0);
    private static uint AddImmediate6(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluImmediate6(op, pc, 0x0);
    private static uint AddRegister(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluRegister(op, pc, 0x0);
    private static uint AddImmediate16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluImmediate16(op, pc, 0x0);
    private static uint AddDirect16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluDirect16(op, pc, 0x0);
    private static uint AddStoreDirect16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluStoreDirect16(op, pc, 0x0);
    private static uint AddIndirect(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluIndirect(op, pc, 0x0);
    private static uint AddDirect6(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluDirect6(op, pc, 0x0);

    private static uint AddWithCarryBpOffset(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluBpOffset(op, pc, 0x1);
    private static uint AddWithCarryImmediate6(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluImmediate6(op, pc, 0x1);
    private static uint AddWithCarryRegister(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluRegister(op, pc, 0x1);
    private static uint AddWithCarryImmediate16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluImmediate16(op, pc, 0x1);
    private static uint AddWithCarryDirect16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluDirect16(op, pc, 0x1);
    private static uint AddWithCarryStoreDirect16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluStoreDirect16(op, pc, 0x1);
    private static uint AddWithCarryIndirect(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluIndirect(op, pc, 0x1);
    private static uint AddWithCarryDirect6(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluDirect6(op, pc, 0x1);

    private static uint SubtractBpOffset(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluBpOffset(op, pc, 0x2);
    private static uint SubtractImmediate6(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluImmediate6(op, pc, 0x2);
    private static uint SubtractRegister(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluRegister(op, pc, 0x2);
    private static uint SubtractImmediate16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluImmediate16(op, pc, 0x2);
    private static uint SubtractDirect16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluDirect16(op, pc, 0x2);
    private static uint SubtractStoreDirect16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluStoreDirect16(op, pc, 0x2);
    private static uint SubtractIndirect(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluIndirect(op, pc, 0x2);
    private static uint SubtractDirect6(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluDirect6(op, pc, 0x2);

    private static uint SubtractWithCarryBpOffset(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluBpOffset(op, pc, 0x3);
    private static uint SubtractWithCarryImmediate6(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluImmediate6(op, pc, 0x3);
    private static uint SubtractWithCarryRegister(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluRegister(op, pc, 0x3);
    private static uint SubtractWithCarryImmediate16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluImmediate16(op, pc, 0x3);
    private static uint SubtractWithCarryDirect16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluDirect16(op, pc, 0x3);
    private static uint SubtractWithCarryStoreDirect16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluStoreDirect16(op, pc, 0x3);
    private static uint SubtractWithCarryIndirect(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluIndirect(op, pc, 0x3);
    private static uint SubtractWithCarryDirect6(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluDirect6(op, pc, 0x3);

    private static uint CompareBpOffset(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluBpOffset(op, pc, 0x4);
    private static uint CompareImmediate6(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluImmediate6(op, pc, 0x4);
    private static uint CompareRegister(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluRegister(op, pc, 0x4);
    private static uint CompareImmediate16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluImmediate16(op, pc, 0x4);
    private static uint CompareDirect16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluDirect16(op, pc, 0x4);
    private static uint CompareStoreDirect16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluStoreDirect16(op, pc, 0x4);
    private static uint CompareIndirect(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluIndirect(op, pc, 0x4);
    private static uint CompareDirect6(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluDirect6(op, pc, 0x4);

    private static uint NegateBpOffset(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluBpOffset(op, pc, 0x6);
    private static uint NegateImmediate6(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluImmediate6(op, pc, 0x6);
    private static uint NegateRegister(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluRegister(op, pc, 0x6);
    private static uint NegateImmediate16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluImmediate16(op, pc, 0x6);
    private static uint NegateDirect16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluDirect16(op, pc, 0x6);
    private static uint NegateStoreDirect16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluStoreDirect16(op, pc, 0x6);
    private static uint NegateIndirect(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluIndirect(op, pc, 0x6);
    private static uint NegateDirect6(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluDirect6(op, pc, 0x6);

    private static uint XorBpOffset(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluBpOffset(op, pc, 0x8);
    private static uint XorImmediate6(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluImmediate6(op, pc, 0x8);
    private static uint XorRegister(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluRegister(op, pc, 0x8);
    private static uint XorImmediate16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluImmediate16(op, pc, 0x8);
    private static uint XorDirect16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluDirect16(op, pc, 0x8);
    private static uint XorStoreDirect16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluStoreDirect16(op, pc, 0x8);
    private static uint XorIndirect(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluIndirect(op, pc, 0x8);
    private static uint XorDirect6(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluDirect6(op, pc, 0x8);

    private static uint LoadBpOffset(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluBpOffset(op, pc, 0x9);
    private static uint LoadImmediate6(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluImmediate6(op, pc, 0x9);
    private static uint LoadRegister(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluRegister(op, pc, 0x9);
    private static uint LoadImmediate16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluImmediate16(op, pc, 0x9);
    private static uint LoadDirect16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluDirect16(op, pc, 0x9);
    private static uint LoadStoreDirect16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluStoreDirect16(op, pc, 0x9);
    private static uint LoadIndirect(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluIndirect(op, pc, 0x9);
    private static uint LoadDirect6(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluDirect6(op, pc, 0x9);

    private static uint OrBpOffset(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluBpOffset(op, pc, 0xa);
    private static uint OrImmediate6(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluImmediate6(op, pc, 0xa);
    private static uint OrRegister(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluRegister(op, pc, 0xa);
    private static uint OrImmediate16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluImmediate16(op, pc, 0xa);
    private static uint OrDirect16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluDirect16(op, pc, 0xa);
    private static uint OrStoreDirect16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluStoreDirect16(op, pc, 0xa);
    private static uint OrIndirect(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluIndirect(op, pc, 0xa);
    private static uint OrDirect6(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluDirect6(op, pc, 0xa);

    private static uint AndBpOffset(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluBpOffset(op, pc, 0xb);
    private static uint AndImmediate6(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluImmediate6(op, pc, 0xb);
    private static uint AndRegister(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluRegister(op, pc, 0xb);
    private static uint AndImmediate16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluImmediate16(op, pc, 0xb);
    private static uint AndDirect16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluDirect16(op, pc, 0xb);
    private static uint AndStoreDirect16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluStoreDirect16(op, pc, 0xb);
    private static uint AndIndirect(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluIndirect(op, pc, 0xb);
    private static uint AndDirect6(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluDirect6(op, pc, 0xb);

    private static uint TestBpOffset(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluBpOffset(op, pc, 0xc);
    private static uint TestImmediate6(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluImmediate6(op, pc, 0xc);
    private static uint TestRegister(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluRegister(op, pc, 0xc);
    private static uint TestImmediate16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluImmediate16(op, pc, 0xc);
    private static uint TestDirect16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluDirect16(op, pc, 0xc);
    private static uint TestStoreDirect16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluStoreDirect16(op, pc, 0xc);
    private static uint TestIndirect(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluIndirect(op, pc, 0xc);
    private static uint TestDirect6(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluDirect6(op, pc, 0xc);

    private static uint StoreBpOffset(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluBpOffset(op, pc, 0xd);
    private static uint StoreImmediate6(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluImmediate6(op, pc, 0xd);
    private static uint StoreRegister(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluRegister(op, pc, 0xd);
    private static uint StoreImmediate16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluImmediate16(op, pc, 0xd);
    private static uint StoreDirect16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluDirect16(op, pc, 0xd);
    private static uint StoreStoreDirect16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluStoreDirect16(op, pc, 0xd);
    private static uint StoreIndirect(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluIndirect(op, pc, 0xd);
    private static uint StoreDirect6(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluDirect6(op, pc, 0xd);

    private static uint ExtendedAddRegister(UnspCpu cpu, ushort extension, uint pc) => cpu.ExecuteExtendedRegister(extension, pc, 0x0);
    private static uint ExtendedAddImmediate6(UnspCpu cpu, ushort extension, uint pc) => cpu.ExecuteExtendedImmediate6(extension, pc, 0x0);
    private static uint ExtendedAddWithCarryRegister(UnspCpu cpu, ushort extension, uint pc) => cpu.ExecuteExtendedRegister(extension, pc, 0x1);
    private static uint ExtendedAddWithCarryImmediate6(UnspCpu cpu, ushort extension, uint pc) => cpu.ExecuteExtendedImmediate6(extension, pc, 0x1);
    private static uint ExtendedSubtractRegister(UnspCpu cpu, ushort extension, uint pc) => cpu.ExecuteExtendedRegister(extension, pc, 0x2);
    private static uint ExtendedSubtractImmediate6(UnspCpu cpu, ushort extension, uint pc) => cpu.ExecuteExtendedImmediate6(extension, pc, 0x2);
    private static uint ExtendedSubtractWithCarryRegister(UnspCpu cpu, ushort extension, uint pc) => cpu.ExecuteExtendedRegister(extension, pc, 0x3);
    private static uint ExtendedSubtractWithCarryImmediate6(UnspCpu cpu, ushort extension, uint pc) => cpu.ExecuteExtendedImmediate6(extension, pc, 0x3);
    private static uint ExtendedCompareRegister(UnspCpu cpu, ushort extension, uint pc) => cpu.ExecuteExtendedRegister(extension, pc, 0x4);
    private static uint ExtendedCompareImmediate6(UnspCpu cpu, ushort extension, uint pc) => cpu.ExecuteExtendedImmediate6(extension, pc, 0x4);
    private static uint ExtendedNegateRegister(UnspCpu cpu, ushort extension, uint pc) => cpu.ExecuteExtendedRegister(extension, pc, 0x6);
    private static uint ExtendedNegateImmediate6(UnspCpu cpu, ushort extension, uint pc) => cpu.ExecuteExtendedImmediate6(extension, pc, 0x6);
    private static uint ExtendedXorRegister(UnspCpu cpu, ushort extension, uint pc) => cpu.ExecuteExtendedRegister(extension, pc, 0x8);
    private static uint ExtendedXorImmediate6(UnspCpu cpu, ushort extension, uint pc) => cpu.ExecuteExtendedImmediate6(extension, pc, 0x8);
    private static uint ExtendedLoadRegister(UnspCpu cpu, ushort extension, uint pc) => cpu.ExecuteExtendedRegister(extension, pc, 0x9);
    private static uint ExtendedLoadImmediate6(UnspCpu cpu, ushort extension, uint pc) => cpu.ExecuteExtendedImmediate6(extension, pc, 0x9);
    private static uint ExtendedOrRegister(UnspCpu cpu, ushort extension, uint pc) => cpu.ExecuteExtendedRegister(extension, pc, 0xa);
    private static uint ExtendedOrImmediate6(UnspCpu cpu, ushort extension, uint pc) => cpu.ExecuteExtendedImmediate6(extension, pc, 0xa);
    private static uint ExtendedAndRegister(UnspCpu cpu, ushort extension, uint pc) => cpu.ExecuteExtendedRegister(extension, pc, 0xb);
    private static uint ExtendedAndImmediate6(UnspCpu cpu, ushort extension, uint pc) => cpu.ExecuteExtendedImmediate6(extension, pc, 0xb);
    private static uint ExtendedTestRegister(UnspCpu cpu, ushort extension, uint pc) => cpu.ExecuteExtendedRegister(extension, pc, 0xc);
    private static uint ExtendedTestImmediate6(UnspCpu cpu, ushort extension, uint pc) => cpu.ExecuteExtendedImmediate6(extension, pc, 0xc);

    /// <summary>The handler for an ALU form and opcode operation bits.</summary>
    private static unsafe delegate*<UnspCpu, ushort, uint, uint> SelectAluHandler(InstructionForm form, int operation)
    {
        return (operation, form) switch
        {
            (0x0, InstructionForm.AluBpOffset) => &AddBpOffset,
            (0x0, InstructionForm.AluImmediate6) => &AddImmediate6,
            (0x0, InstructionForm.AluRegister) => &AddRegister,
            (0x0, InstructionForm.AluImmediate16) => &AddImmediate16,
            (0x0, InstructionForm.AluDirect16) => &AddDirect16,
            (0x0, InstructionForm.AluStoreDirect16) => &AddStoreDirect16,
            (0x0, InstructionForm.AluIndirect) => &AddIndirect,
            (0x0, InstructionForm.AluDirect6) => &AddDirect6,
            (0x1, InstructionForm.AluBpOffset) => &AddWithCarryBpOffset,
            (0x1, InstructionForm.AluImmediate6) => &AddWithCarryImmediate6,
            (0x1, InstructionForm.AluRegister) => &AddWithCarryRegister,
            (0x1, InstructionForm.AluImmediate16) => &AddWithCarryImmediate16,
            (0x1, InstructionForm.AluDirect16) => &AddWithCarryDirect16,
            (0x1, InstructionForm.AluStoreDirect16) => &AddWithCarryStoreDirect16,
            (0x1, InstructionForm.AluIndirect) => &AddWithCarryIndirect,
            (0x1, InstructionForm.AluDirect6) => &AddWithCarryDirect6,
            (0x2, InstructionForm.AluBpOffset) => &SubtractBpOffset,
            (0x2, InstructionForm.AluImmediate6) => &SubtractImmediate6,
            (0x2, InstructionForm.AluRegister) => &SubtractRegister,
            (0x2, InstructionForm.AluImmediate16) => &SubtractImmediate16,
            (0x2, InstructionForm.AluDirect16) => &SubtractDirect16,
            (0x2, InstructionForm.AluStoreDirect16) => &SubtractStoreDirect16,
            (0x2, InstructionForm.AluIndirect) => &SubtractIndirect,
            (0x2, InstructionForm.AluDirect6) => &SubtractDirect6,
            (0x3, InstructionForm.AluBpOffset) => &SubtractWithCarryBpOffset,
            (0x3, InstructionForm.AluImmediate6) => &SubtractWithCarryImmediate6,
            (0x3, InstructionForm.AluRegister) => &SubtractWithCarryRegister,
            (0x3, InstructionForm.AluImmediate16) => &SubtractWithCarryImmediate16,
            (0x3, InstructionForm.AluDirect16) => &SubtractWithCarryDirect16,
            (0x3, InstructionForm.AluStoreDirect16) => &SubtractWithCarryStoreDirect16,
            (0x3, InstructionForm.AluIndirect) => &SubtractWithCarryIndirect,
            (0x3, InstructionForm.AluDirect6) => &SubtractWithCarryDirect6,
            (0x4, InstructionForm.AluBpOffset) => &CompareBpOffset,
            (0x4, InstructionForm.AluImmediate6) => &CompareImmediate6,
            (0x4, InstructionForm.AluRegister) => &CompareRegister,
            (0x4, InstructionForm.AluImmediate16) => &CompareImmediate16,
            (0x4, InstructionForm.AluDirect16) => &CompareDirect16,
            (0x4, InstructionForm.AluStoreDirect16) => &CompareStoreDirect16,
            (0x4, InstructionForm.AluIndirect) => &CompareIndirect,
            (0x4, InstructionForm.AluDirect6) => &CompareDirect6,
            (0x6, InstructionForm.AluBpOffset) => &NegateBpOffset,
            (0x6, InstructionForm.AluImmediate6) => &NegateImmediate6,
            (0x6, InstructionForm.AluRegister) => &NegateRegister,
            (0x6, InstructionForm.AluImmediate16) => &NegateImmediate16,
            (0x6, InstructionForm.AluDirect16) => &NegateDirect16,
            (0x6, InstructionForm.AluStoreDirect16) => &NegateStoreDirect16,
            (0x6, InstructionForm.AluIndirect) => &NegateIndirect,
            (0x6, InstructionForm.AluDirect6) => &NegateDirect6,
            (0x8, InstructionForm.AluBpOffset) => &XorBpOffset,
            (0x8, InstructionForm.AluImmediate6) => &XorImmediate6,
            (0x8, InstructionForm.AluRegister) => &XorRegister,
            (0x8, InstructionForm.AluImmediate16) => &XorImmediate16,
            (0x8, InstructionForm.AluDirect16) => &XorDirect16,
            (0x8, InstructionForm.AluStoreDirect16) => &XorStoreDirect16,
            (0x8, InstructionForm.AluIndirect) => &XorIndirect,
            (0x8, InstructionForm.AluDirect6) => &XorDirect6,
            (0x9, InstructionForm.AluBpOffset) => &LoadBpOffset,
            (0x9, InstructionForm.AluImmediate6) => &LoadImmediate6,
            (0x9, InstructionForm.AluRegister) => &LoadRegister,
            (0x9, InstructionForm.AluImmediate16) => &LoadImmediate16,
            (0x9, InstructionForm.AluDirect16) => &LoadDirect16,
            (0x9, InstructionForm.AluStoreDirect16) => &LoadStoreDirect16,
            (0x9, InstructionForm.AluIndirect) => &LoadIndirect,
            (0x9, InstructionForm.AluDirect6) => &LoadDirect6,
            (0xa, InstructionForm.AluBpOffset) => &OrBpOffset,
            (0xa, InstructionForm.AluImmediate6) => &OrImmediate6,
            (0xa, InstructionForm.AluRegister) => &OrRegister,
            (0xa, InstructionForm.AluImmediate16) => &OrImmediate16,
            (0xa, InstructionForm.AluDirect16) => &OrDirect16,
            (0xa, InstructionForm.AluStoreDirect16) => &OrStoreDirect16,
            (0xa, InstructionForm.AluIndirect) => &OrIndirect,
            (0xa, InstructionForm.AluDirect6) => &OrDirect6,
            (0xb, InstructionForm.AluBpOffset) => &AndBpOffset,
            (0xb, InstructionForm.AluImmediate6) => &AndImmediate6,
            (0xb, InstructionForm.AluRegister) => &AndRegister,
            (0xb, InstructionForm.AluImmediate16) => &AndImmediate16,
            (0xb, InstructionForm.AluDirect16) => &AndDirect16,
            (0xb, InstructionForm.AluStoreDirect16) => &AndStoreDirect16,
            (0xb, InstructionForm.AluIndirect) => &AndIndirect,
            (0xb, InstructionForm.AluDirect6) => &AndDirect6,
            (0xc, InstructionForm.AluBpOffset) => &TestBpOffset,
            (0xc, InstructionForm.AluImmediate6) => &TestImmediate6,
            (0xc, InstructionForm.AluRegister) => &TestRegister,
            (0xc, InstructionForm.AluImmediate16) => &TestImmediate16,
            (0xc, InstructionForm.AluDirect16) => &TestDirect16,
            (0xc, InstructionForm.AluStoreDirect16) => &TestStoreDirect16,
            (0xc, InstructionForm.AluIndirect) => &TestIndirect,
            (0xc, InstructionForm.AluDirect6) => &TestDirect6,
            (0xd, InstructionForm.AluBpOffset) => &StoreBpOffset,
            (0xd, InstructionForm.AluImmediate6) => &StoreImmediate6,
            (0xd, InstructionForm.AluRegister) => &StoreRegister,
            (0xd, InstructionForm.AluImmediate16) => &StoreImmediate16,
            (0xd, InstructionForm.AluDirect16) => &StoreDirect16,
            (0xd, InstructionForm.AluStoreDirect16) => &StoreStoreDirect16,
            (0xd, InstructionForm.AluIndirect) => &StoreIndirect,
            (0xd, InstructionForm.AluDirect6) => &StoreDirect6,
            // Undefined operations 5 and 7 have no effect.
            (_, InstructionForm.AluBpOffset) => &AluBpOffset,
            (_, InstructionForm.AluImmediate6) => &AluImmediate6,
            (_, InstructionForm.AluRegister) => &AluRegister,
            (_, InstructionForm.AluImmediate16) => &AluImmediate16,
            (_, InstructionForm.AluDirect16) => &AluDirect16,
            (_, InstructionForm.AluStoreDirect16) => &AluStoreDirect16,
            (_, InstructionForm.AluIndirect) => &AluIndirect,
            (_, InstructionForm.AluDirect6) => &AluDirect6,
            _ => throw new ArgumentOutOfRangeException(nameof(form))
        };
    }

    /// <summary>The handler for an extended register or IM6 form and extension operation bits.</summary>
    private static unsafe delegate*<UnspCpu, ushort, uint, uint> SelectExtendedAluHandler(bool register, int operation)
    {
        return (operation, register) switch
        {
            (0x0, true) => &ExtendedAddRegister,
            (0x0, false) => &ExtendedAddImmediate6,
            (0x1, true) => &ExtendedAddWithCarryRegister,
            (0x1, false) => &ExtendedAddWithCarryImmediate6,
            (0x2, true) => &ExtendedSubtractRegister,
            (0x2, false) => &ExtendedSubtractImmediate6,
            (0x3, true) => &ExtendedSubtractWithCarryRegister,
            (0x3, false) => &ExtendedSubtractWithCarryImmediate6,
            (0x4, true) => &ExtendedCompareRegister,
            (0x4, false) => &ExtendedCompareImmediate6,
            (0x6, true) => &ExtendedNegateRegister,
            (0x6, false) => &ExtendedNegateImmediate6,
            (0x8, true) => &ExtendedXorRegister,
            (0x8, false) => &ExtendedXorImmediate6,
            (0x9, true) => &ExtendedLoadRegister,
            (0x9, false) => &ExtendedLoadImmediate6,
            (0xa, true) => &ExtendedOrRegister,
            (0xa, false) => &ExtendedOrImmediate6,
            (0xb, true) => &ExtendedAndRegister,
            (0xb, false) => &ExtendedAndImmediate6,
            (0xc, true) => &ExtendedTestRegister,
            (0xc, false) => &ExtendedTestImmediate6,
            // Store and the undefined codes take the generic extended decoder.
            _ => &ExtendedOnRegisters
        };
    }
}
