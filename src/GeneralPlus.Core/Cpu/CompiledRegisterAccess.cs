// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>
/// How compiled code may access a hardware register without returning to C#,
/// from the register's declarations (docs/WASM_RECOMPILER.md).
/// </summary>
[Flags]
public enum CompiledRegisterAccess
{
    /// <summary>Every access returns to C#.</summary>
    None = 0,
    /// <summary>
    /// Reads have no side effects and the value changes only at peripheral
    /// edges or register writes, so one value holds for a compiled call.
    /// Without a reader the value is the stored word.
    /// </summary>
    StableRead = 1,
    /// <summary>A write only stores the word: no handler, no timing.</summary>
    PlainStore = 2,
    /// <summary>
    /// A write stores the word and has an effect that may run after the call
    /// returns: it depends only on the old and new value and a captured
    /// register, and changes nothing the CPU can read.
    /// </summary>
    QueuedWrite = 4,
}
