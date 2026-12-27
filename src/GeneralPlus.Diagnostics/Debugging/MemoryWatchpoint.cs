// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Debugging;

/// <summary>
/// CPU and DMA accesses to a word range; with <paramref name="Value"/>, only accesses
/// that read or write that value.
/// </summary>
/// <param name="Address">First watched word address, as the CPU addresses memory; the same word reached by another address counts too.</param>
/// <param name="Length">Number of watched words.</param>
/// <param name="Access"><c>r</c> for reads (including instruction fetches), <c>w</c> for writes, or <c>rw</c> for both.</param>
/// <param name="Value">The value an access must read or write; null for any value.</param>
public sealed record MemoryWatchpoint(uint Address, uint Length = 1, string Access = "w", ushort? Value = null)
{
    /// <summary>Checks that the range lies in the 22-bit address space and the access kind is known.</summary>
    /// <exception cref="ArgumentException">The range or access kind is invalid.</exception>
    public void Validate()
    {
        if (Length == 0 || Address > 0x3fffff || Length > 0x400000 - Address || Access is not ("r" or "w" or "rw"))
        {
            throw new ArgumentException("Watchpoints need a CPU word range and access r, w or rw.");
        }
    }

    /// <summary>Whether an access hits this watchpoint.</summary>
    /// <param name="address">Word address accessed.</param>
    /// <param name="value">Value read or written.</param>
    /// <param name="write">Whether the access is a write.</param>
    public bool Matches(uint address, ushort value, bool write) => address >= Address && address - Address < Length
        && (Access == "rw" || Access == (write ? "w" : "r"))
        && (Value is null || Value == value);
}
