// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Instruction handlers referenced by the dispatch table. Each receives the
/// program counter after the opcode word and returns the next one.
/// </summary>
/// <remarks>
/// Handlers named OnRegisters run reference-derived code that uses PC or SR
/// as data: they make those registers current first and reload the program
/// counter from them afterwards.
/// </remarks>
public sealed partial class UnspCpu
{
    private static uint Jump(UnspCpu cpu, ushort op, uint pc)
    {
        return cpu.ExecuteJump(op, pc);
    }

    private static uint ControlGroup0(UnspCpu cpu, ushort op, uint pc)
    {
        cpu.ExecuteFxxx000Group(op);
        return pc;
    }

    // ALU forms with the operation read from opcode bits 15-12. The defined
    // operations have constant-operation handlers (UnspCpu.AluHandlers.cs);
    // these serve the undefined codes 5 and 7, which have no effect.
    private static uint AluBpOffset(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluBpOffset(op, pc, (ushort)(op >> 12));
    private static uint AluImmediate6(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluImmediate6(op, pc, (ushort)(op >> 12));
    private static uint AluRegister(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluRegister(op, pc, (ushort)(op >> 12));
    private static uint AluImmediate16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluImmediate16(op, pc, (ushort)(op >> 12));
    private static uint AluDirect16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluDirect16(op, pc, (ushort)(op >> 12));
    private static uint AluStoreDirect16(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluStoreDirect16(op, pc, (ushort)(op >> 12));
    private static uint AluIndirect(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluIndirect(op, pc, (ushort)(op >> 12));
    private static uint AluDirect6(UnspCpu cpu, ushort op, uint pc) => cpu.ExecuteAluDirect6(op, pc, (ushort)(op >> 12));

    private static uint BitGroupOnRegisters(UnspCpu cpu, ushort op, uint pc)
    {
        cpu.SetRegisterProgramCounter(pc);
        cpu.ExecuteExxxGroup(op);
        return cpu.RegisterProgramCounter;
    }

    private static uint PushOnRegisters(UnspCpu cpu, ushort op, uint pc)
    {
        cpu.SetRegisterProgramCounter(pc);
        cpu.ExecutePush(op);
        return cpu.RegisterProgramCounter;
    }

    private static uint PopOrReturnOnRegisters(UnspCpu cpu, ushort op, uint pc)
    {
        cpu.SetRegisterProgramCounter(pc);
        cpu.ExecutePopOrReturn(op);
        return cpu.RegisterProgramCounter;
    }

    private static uint RemainingOnRegisters(UnspCpu cpu, ushort op, uint pc)
    {
        cpu.SetRegisterProgramCounter(pc);
        cpu.ExecuteRemaining(op);
        return cpu.RegisterProgramCounter;
    }

    /// <summary>pc = imm16, which compilers use for jumps too far for a relative one.</summary>
    private static uint LoadProgramCounter(UnspCpu cpu, ushort op, uint pc)
    {
        uint target = RemainingOnRegisters(cpu, op, pc);
        // Loops also close with it; only loop observation reads this.
        if (target < pc)
        {
            cpu._instructionAccess |= AccessBackwardBranch;
        }
        return target;
    }

    private static uint ControlGroup0OnRegisters(UnspCpu cpu, ushort op, uint pc)
    {
        cpu.SetRegisterProgramCounter(pc);
        cpu.ExecuteFxxx000Group(op);
        return cpu.RegisterProgramCounter;
    }

    private static uint ControlGroup1OnRegisters(UnspCpu cpu, ushort op, uint pc)
    {
        cpu.SetRegisterProgramCounter(pc);
        cpu.ExecuteFxxx001Group(op);
        return cpu.RegisterProgramCounter;
    }

    private static uint ControlGroup2OnRegisters(UnspCpu cpu, ushort op, uint pc)
    {
        cpu.SetRegisterProgramCounter(pc);
        cpu.ExecuteFxxx010Group(op);
        return cpu.RegisterProgramCounter;
    }

    private static uint ControlGroup3OnRegisters(UnspCpu cpu, ushort op, uint pc)
    {
        cpu.SetRegisterProgramCounter(pc);
        cpu.ExecuteFxxx011Group(op);
        return cpu.RegisterProgramCounter;
    }

    private static uint ControlGroup4OnRegisters(UnspCpu cpu, ushort op, uint pc)
    {
        cpu.SetRegisterProgramCounter(pc);
        cpu.ExecuteFxxx100Group(op);
        return cpu.RegisterProgramCounter;
    }

    private static uint ControlGroup5OnRegisters(UnspCpu cpu, ushort op, uint pc)
    {
        cpu.SetRegisterProgramCounter(pc);
        cpu.ExecuteFxxx101Group(op);
        return cpu.RegisterProgramCounter;
    }

    private static uint ControlGroup6OnRegisters(UnspCpu cpu, ushort op, uint pc)
    {
        cpu.SetRegisterProgramCounter(pc);
        cpu.ExecuteFxxx110Group(op);
        return cpu.RegisterProgramCounter;
    }

    private static uint ControlGroup7OnRegisters(UnspCpu cpu, ushort op, uint pc)
    {
        cpu.SetRegisterProgramCounter(pc);
        cpu.ExecuteFxxx111Group(op);
        return cpu.RegisterProgramCounter;
    }

    /// <summary>Extended opcode (0xff80): dispatch on the extension word.</summary>
    private static unsafe uint Extended(UnspCpu cpu, ushort op, uint pc)
    {
        ushort extension = cpu.ReadInstructionWord(pc);
        cpu._instructionTiming = ExtendedTimings[extension];
        return ExtendedHandlers[extension](cpu, extension, (pc + 1) & ProgramCounterMask);
    }

    private static uint ExtendedOnRegisters(UnspCpu cpu, ushort extension, uint pc)
    {
        cpu.SetRegisterProgramCounter(pc);
        cpu.ExecuteExtendedOperation(0xff80, extension);
        return cpu.RegisterProgramCounter;
    }
}
