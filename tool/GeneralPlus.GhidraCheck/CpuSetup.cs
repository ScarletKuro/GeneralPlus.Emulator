// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.GhidraCheck;

/// <summary>Registers an instruction starts with: SP, R1-R4, BP, SR, an unused PC, R8-R15, and FR.</summary>
internal sealed record CpuSetup(ushort[] Registers, ushort InnerFlags)
{
    /// <summary>
    /// Between them the setups take and pass every conditional jump, carry in and out, step
    /// pointers over the end of a segment, and shift bits in from the buffer.
    /// </summary>
    public static IReadOnlyList<CpuSetup> All { get; } =
    [
        new([0x2700, 0x0009, 0x0103, 0x8421, 0x0305, 0x0407, 0x0800, 0, 0x0509, 0x060b, 0x9d0d, 0x070f, 0x0811, 0x0913, 0x0a15, 0x0b17], 0x0808),
        new([0x2fff, 0xffff, 0x8000, 0x7fff, 0x0001, 0x7fff, 0xf3c0, 0, 0xffff, 0x8000, 0x7fff, 0x0000, 0x0001, 0xfffe, 0x1234, 0xffff], 0x0d08),
        new([0x3456, 0x0000, 0x7fff, 0xffff, 0x0010, 0xffff, 0x0a40, 0, 0x0000, 0xffff, 0x8001, 0x5555, 0x7fff, 0x0000, 0xaaaa, 0x0001], 0x0288)
    ];
}
