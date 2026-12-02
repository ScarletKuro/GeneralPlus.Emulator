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
        cpu.execute_fxxx_000_group(op);
        return pc;
    }

    private static uint AluBpOffset<TOperation>(UnspCpu cpu, ushort op, uint pc)
        where TOperation : struct, IAluOperation
    {
        return cpu.ExecuteAluBpOffset<TOperation>(op, pc);
    }

    /// <summary>r op= imm6</summary>
    private static uint AluImmediate6<TOperation>(UnspCpu cpu, ushort op, uint pc)
        where TOperation : struct, IAluOperation
    {
        cpu.ExecuteAlu<TOperation>(op, (ushort)cpu._registers[op >> 9 & 7], (ushort)(op & 0x3f), 0);
        return pc;
    }

    /// <summary>r op= rs</summary>
    private static uint AluRegister<TOperation>(UnspCpu cpu, ushort op, uint pc)
        where TOperation : struct, IAluOperation
    {
        cpu.ExecuteAlu<TOperation>(op, (ushort)cpu._registers[op >> 9 & 7], (ushort)cpu._registers[op & 7], 0);
        return pc;
    }

    private static uint AluImmediate16<TOperation>(UnspCpu cpu, ushort op, uint pc)
        where TOperation : struct, IAluOperation
    {
        return cpu.ExecuteAluImmediate16<TOperation>(op, pc);
    }

    private static uint AluDirect16<TOperation>(UnspCpu cpu, ushort op, uint pc)
        where TOperation : struct, IAluOperation
    {
        return cpu.ExecuteAluDirect16<TOperation>(op, pc);
    }

    private static uint AluStoreDirect16<TOperation>(UnspCpu cpu, ushort op, uint pc)
        where TOperation : struct, IAluOperation
    {
        return cpu.ExecuteAluStoreDirect16<TOperation>(op, pc);
    }

    private static uint AluIndirect<TOperation>(UnspCpu cpu, ushort op, uint pc)
        where TOperation : struct, IAluOperation
    {
        return cpu.ExecuteAluIndirect<TOperation>(op, pc);
    }

    private static uint AluDirect6<TOperation>(UnspCpu cpu, ushort op, uint pc)
        where TOperation : struct, IAluOperation
    {
        return cpu.ExecuteAluDirect6<TOperation>(op, pc);
    }

    private static uint BitGroupOnRegisters(UnspCpu cpu, ushort op, uint pc)
    {
        cpu.SetRegisterProgramCounter(pc);
        cpu.execute_exxx_group(op);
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
        cpu.execute_remaining(op);
        return cpu.RegisterProgramCounter;
    }

    private static uint ControlGroup0OnRegisters(UnspCpu cpu, ushort op, uint pc)
    {
        cpu.SetRegisterProgramCounter(pc);
        cpu.execute_fxxx_000_group(op);
        return cpu.RegisterProgramCounter;
    }

    private static uint ControlGroup1OnRegisters(UnspCpu cpu, ushort op, uint pc)
    {
        cpu.SetRegisterProgramCounter(pc);
        cpu.execute_fxxx_001_group(op);
        return cpu.RegisterProgramCounter;
    }

    private static uint ControlGroup2OnRegisters(UnspCpu cpu, ushort op, uint pc)
    {
        cpu.SetRegisterProgramCounter(pc);
        cpu.execute_fxxx_010_group(op);
        return cpu.RegisterProgramCounter;
    }

    private static uint ControlGroup3OnRegisters(UnspCpu cpu, ushort op, uint pc)
    {
        cpu.SetRegisterProgramCounter(pc);
        cpu.execute_fxxx_011_group(op);
        return cpu.RegisterProgramCounter;
    }

    private static uint ControlGroup4OnRegisters(UnspCpu cpu, ushort op, uint pc)
    {
        cpu.SetRegisterProgramCounter(pc);
        cpu.execute_fxxx_100_group(op);
        return cpu.RegisterProgramCounter;
    }

    private static uint ControlGroup5OnRegisters(UnspCpu cpu, ushort op, uint pc)
    {
        cpu.SetRegisterProgramCounter(pc);
        cpu.execute_fxxx_101_group(op);
        return cpu.RegisterProgramCounter;
    }

    private static uint ControlGroup6OnRegisters(UnspCpu cpu, ushort op, uint pc)
    {
        cpu.SetRegisterProgramCounter(pc);
        cpu.execute_fxxx_110_group(op);
        return cpu.RegisterProgramCounter;
    }

    private static uint ControlGroup7OnRegisters(UnspCpu cpu, ushort op, uint pc)
    {
        cpu.SetRegisterProgramCounter(pc);
        cpu.execute_fxxx_111_group(op);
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
        cpu.execute_extended_operation(0xff80, extension);
        return cpu.RegisterProgramCounter;
    }

    /// <summary>Ra op= Rb over R0-R15, neither of them SR or PC</summary>
    private static uint ExtendedRegister<TOperation>(UnspCpu cpu, ushort extension, uint pc)
        where TOperation : struct, IAluOperation
    {
        int ra = (extension >> 9 & 7) | (extension >> 5 & 8);
        ushort left = (ushort)cpu._registers[ra];
        uint result = 0;
        if (cpu.do_basic_alu_ops(TOperation.Code, ref result, left, (ushort)cpu._registers[extension & 15], left, true))
        {
            cpu._registers[ra] = (ushort)result;
        }
        return pc;
    }

    /// <summary>Rx op= imm6 for Rx in R8-R15</summary>
    private static uint ExtendedImmediate6<TOperation>(UnspCpu cpu, ushort extension, uint pc)
        where TOperation : struct, IAluOperation
    {
        int rx = (extension >> 9 & 7) + 8;
        uint result = 0;
        if (cpu.do_basic_alu_ops(TOperation.Code, ref result, (ushort)cpu._registers[rx], (ushort)(extension & 0x3f), 0, true))
        {
            cpu._registers[rx] = (ushort)result;
        }
        return pc;
    }
}
