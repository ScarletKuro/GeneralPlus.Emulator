// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Compilation;

/// <summary>The value types generated code works with.</summary>
public enum CodeType
{
    /// <summary>A 32-bit integer.</summary>
    I32,

    /// <summary>A 64-bit integer.</summary>
    I64,

    /// <summary>
    /// A host address: 32 bits in WebAssembly, the native pointer size where
    /// code is compiled to native instructions. Adding a 32-bit offset gives
    /// another address, which loads and stores take.
    /// </summary>
    Address,
}
