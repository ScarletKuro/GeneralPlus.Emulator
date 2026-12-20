// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Where a chip places its reset vector and the memory the CPU may access
/// without the bus: internal RAM from word 0, a boot ROM and an
/// execute-in-place flash window. Everything else, the hardware registers
/// included, goes through the bus.
/// </summary>
/// <remarks>
/// RAM and hardware registers lie below <see cref="BootRomStart"/>; those are
/// the data addresses loop fast-forward records. Boot ROM code counts as BIOS,
/// code at or above <see cref="FlashStart"/> as game code. The CPU copies the
/// bounds into its own fields, and compiled code carries them as constants.
/// RAM and boot ROM bounds are multiples of 0x400 words below 0x10000: the
/// interpreter finds those reads with one bit per page, as cheaply as it did
/// with fixed addresses.
/// <para>
/// The record describes chips laid out as RAM, hardware registers, a
/// non-empty boot ROM and then the flash window, in that order; that is the
/// GPL951xx's shape, not a property of every µ'nSP 2.0 chip. A chip without
/// a boot ROM, or with registers above it, needs this contract and the loop
/// analysis's data range (everything below the boot ROM) extended first.
/// </para>
/// </remarks>
/// <param name="RamEnd">One past the last RAM word, which has no access side effects.</param>
/// <param name="BootRomStart">First word of the boot ROM, read directly.</param>
/// <param name="BootRomEnd">One past the last boot ROM word.</param>
/// <param name="FlashStart">First word of the flash window, read directly while unbanked.</param>
/// <param name="FlashEnd">One past the last word of the flash window.</param>
/// <param name="ResetVector">The word holding the program counter loaded at reset.</param>
public sealed record UnspMemoryLayout(uint RamEnd, uint BootRomStart, uint BootRomEnd, uint FlashStart, uint FlashEnd,
    uint ResetVector)
{
    /// <summary>Checks that the regions are in address order and every address within the 22-bit address space.</summary>
    /// <exception cref="ArgumentException">The regions overlap or are out of order.</exception>
    public void Validate()
    {
        if (RamEnd == 0 || RamEnd > BootRomStart || BootRomStart >= BootRomEnd || BootRomEnd > FlashStart
            || FlashStart >= FlashEnd || FlashEnd > UnspCpu.ProgramCounterMask + 1
            || ResetVector > UnspCpu.ProgramCounterMask)
        {
            throw new ArgumentException(
                $"Memory regions must be in order: RAM, boot ROM, flash, within 22 bits ({this}).");
        }
        // The interpreter finds RAM and boot ROM reads with one bit per page.
        if (RamEnd % UnspCpu.DirectPageSize != 0 || BootRomStart % UnspCpu.DirectPageSize != 0
            || BootRomEnd % UnspCpu.DirectPageSize != 0 || BootRomEnd > UnspCpu.DirectPageLimit)
        {
            throw new ArgumentException(
                $"RAM and boot ROM bounds must be multiples of 0x{UnspCpu.DirectPageSize:x} words, below 0x{UnspCpu.DirectPageLimit:x} ({this}).");
        }
    }
}
