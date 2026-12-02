// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>
/// The 22-bit program counter. Architecturally it lives in the PC register
/// (low 16 bits) and the code-segment bits of SR (bits 5-0). Splitting it
/// across two registers costs a read-modify-write of both on every
/// instruction, so during execution a single field holds it instead.
/// </summary>
/// <remarks>
/// Outside execution (between runs, for tests, checkpoints and debuggers)
/// the registers are authoritative. <see cref="BeginExecution"/> loads the
/// field from them and <see cref="EndExecution"/> writes it back. During
/// execution, opcodes that use PC or SR as data, change the stack or
/// control flow through registers (register-mode opcodes, decided once per
/// opcode), and interrupt entry run with the registers made current and the
/// field reloaded afterwards, so their semantics are unchanged.
/// </remarks>
public sealed partial class UnspCpu
{
    private const uint ProgramCounterMask = 0x3fffff;

    private uint _pc;
    private bool _executing;

    /// <summary>The 22-bit program counter.</summary>
    public uint ProgramCounter => _executing ? _pc : RegisterProgramCounter;

    public void SetProgramCounter(uint value)
    {
        SetRegisterProgramCounter(value);
        if (_executing)
        {
            _pc = value & ProgramCounterMask;
        }
    }

    /// <summary>Start a run: the program counter field takes over from the registers.</summary>
    internal void BeginExecution()
    {
        _pc = RegisterProgramCounter;
        _executing = true;
    }

    /// <summary>End a run: the registers become authoritative again.</summary>
    internal void EndExecution()
    {
        WriteProgramCounterRegisters();
        _executing = false;
    }

    /// <summary>Make the PC register and SR code segment current, for code that reads them during execution.</summary>
    internal void WriteProgramCounterRegisters()
    {
        if (_executing)
        {
            SetRegisterProgramCounter(_pc);
        }
    }

    /// <summary>Reload the field after code that may have changed the PC register or SR.</summary>
    private void ReadProgramCounterRegisters()
    {
        _pc = RegisterProgramCounter;
    }

    /// <summary>Fetch the instruction word at the program counter and step past it.</summary>
    private ushort FetchImmediate()
    {
        uint address = _pc;
        ushort value = ReadInstructionWord(address);
        _pc = (address + 1) & ProgramCounterMask;
        return value;
    }
}
