// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu.Compilation;

/// <summary>WebAssembly value types, by their binary encoding.</summary>
internal enum WasmValueType : byte
{
    I32 = 0x7f,
    I64 = 0x7e,
}
