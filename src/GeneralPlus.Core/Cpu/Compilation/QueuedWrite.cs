// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices;

namespace GeneralPlus.Core.Cpu.Compilation;

/// <summary>
/// A register write whose effect runs after the word was stored: one entry
/// of the queued-write buffer that compiled code fills
/// (<see cref="CompiledContext.QueueEntrySize"/> bytes, in this field order).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 2)]
public readonly struct QueuedWrite
{
    /// <summary>Register word address.</summary>
    public readonly ushort Address;

    /// <summary>The register's word before the write.</summary>
    public readonly ushort Old;

    /// <summary>The written word.</summary>
    public readonly ushort Value;

    /// <summary>The word of the register the effect captures, as it was when the word was written.</summary>
    public readonly ushort Captured;

    /// <summary>Describe one queued write.</summary>
    public QueuedWrite(ushort address, ushort old, ushort value, ushort captured)
    {
        Address = address;
        Old = old;
        Value = value;
        Captured = captured;
    }
}
